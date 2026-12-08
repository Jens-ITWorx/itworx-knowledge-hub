using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Domain.Sources;

namespace ItWorx.KnowledgeHub.Application.Sources.UseCases;

public sealed record GitSyncResult(
    GitSyncStatus Status,
    string? ErrorCode,
    string? Branch,
    string? CommitSha,
    int Created,
    int Updated,
    int Unchanged,
    int Conflicts,
    int Removed,
    int Skipped)
{
    public static GitSyncResult Failure(string code) => new(GitSyncStatus.Failed, code, null, null, 0, 0, 0, 0, 0, 0);

    /// <summary>The first skipped files with their reason, at most
    /// <see cref="GitSyncSkippedFile.MaxRecorded"/>; <see cref="Skipped"/> stays the full count.</summary>
    public IReadOnlyList<GitSyncSkippedFile> SkippedFiles { get; init; } = [];
}

/// <summary>A repository file the synchronisation did not mirror, with a fixed reason code:
/// <c>too_large</c>, <c>file_limit</c>, <c>not_found</c>, <c>invalid_response</c> (for
/// example not valid UTF-8) or <c>ambiguous_markers</c>. Paths are repository paths.</summary>
public sealed record GitSyncSkippedFile(string Path, string Reason)
{
    public const int MaxRecorded = 20;
}

/// <summary>
/// Mirrors the selected Markdown files of one Gitea repository into pages (M13, ADR-045).
/// Only the managed region of a page is ever replaced; user notes stay. A managed region
/// edited in the knowledge base is a conflict and is never overwritten silently. Files
/// removed from the repository move their page to the trash, where it stays restorable.
/// Each document is saved in its own transaction, so one bad file never undoes the rest.
/// </summary>
public sealed class SyncGitDocumentSourceUseCase(
    IGitDocumentSourceRepository sources,
    IGitRepositoryReader reader,
    IPageRepository pages,
    IDataSourceRepository dataSources,
    IAuditEventRecorder auditEvents,
    GitDocumentSyncOptions options,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan TrashRetention = TimeSpan.FromDays(30);

    public async Task<GitSyncResult> ExecuteAsync(Guid workspaceId, Guid sourceId, Guid actorId, string? correlationId, CancellationToken cancellationToken)
    {
        var source = await sources.FindAsync(workspaceId, sourceId, cancellationToken);
        if (source is null)
        {
            return GitSyncResult.Failure("source_not_found");
        }

        if (!source.Enabled)
        {
            return GitSyncResult.Failure("source_disabled");
        }

        GitSyncResult result;
        try
        {
            result = await SyncAsync(source, actorId, cancellationToken);
        }
        catch (GitReadException exception)
        {
            result = GitSyncResult.Failure(exception.CodeName);
        }

        var now = timeProvider.GetUtcNow();
        source.RecordSync(result.Status, result.Branch, result.CommitSha, result.ErrorCode, JsonSerializer.Serialize(new
        {
            created = result.Created,
            updated = result.Updated,
            unchanged = result.Unchanged,
            conflicts = result.Conflicts,
            removed = result.Removed,
            skipped = result.Skipped,
            skippedFiles = result.SkippedFiles.Select(file => new { path = file.Path, reason = file.Reason })
        }), now);
        await ObserveAsync(source, result, correlationId, now, cancellationToken);
        auditEvents.Add(new AuditEventRecord(
            AuditActorKind.System,
            actorId,
            Source: "gitea-sync",
            Action: result.Status == GitSyncStatus.Failed ? "gitea.sync_failed" : "gitea.synced",
            TargetType: "git_document_source",
            TargetId: source.Id.ToString(),
            Summary: result.Status == GitSyncStatus.Failed
                ? $"Gitea-synchronisatie van {source.Repository} mislukt ({result.ErrorCode})."
                : $"Gitea {source.Repository}@{Short(result.CommitSha)}: {result.Created} nieuw, {result.Updated} bijgewerkt, {result.Unchanged} ongewijzigd, {result.Conflicts} conflict, {result.Removed} verwijderd, {result.Skipped} overgeslagen.",
            correlationId,
            now));
        await sources.SaveAsync(cancellationToken);
        return result;
    }

    private async Task<GitSyncResult> SyncAsync(GitDocumentSource source, Guid actorId, CancellationToken cancellationToken)
    {
        if (!reader.IsConfigured)
        {
            return GitSyncResult.Failure("not_configured");
        }

        var head = await reader.GetBranchHeadAsync(source.Repository, source.Branch, cancellationToken);
        var root = await EnsureRootPageAsync(source, actorId, cancellationToken);
        if (root is null)
        {
            return GitSyncResult.Failure("root_trashed");
        }

        var files = (await reader.ListFilesAsync(source.Repository, head.CommitSha, cancellationToken))
            .Where(file => source.Includes(file.Path))
            .OrderBy(file => file.Path, StringComparer.Ordinal)
            .ToList();
        var skipped = 0;
        var skippedFiles = new List<GitSyncSkippedFile>();
        void Skip(string path, string reason)
        {
            skipped++;
            if (skippedFiles.Count < GitSyncSkippedFile.MaxRecorded)
            {
                skippedFiles.Add(new GitSyncSkippedFile(path, reason));
            }
        }

        var oversized = files.Where(file => file.Size > options.MaxFileBytes).ToList();
        foreach (var file in oversized)
        {
            Skip(file.Path, "too_large");
        }

        files = files.Except(oversized).ToList();
        var capped = files.Count > options.MaxFiles;
        if (capped)
        {
            foreach (var file in files.Skip(options.MaxFiles))
            {
                Skip(file.Path, "file_limit");
            }

            files = files.Take(options.MaxFiles).ToList();
        }

        var links = (await sources.GetLinksAsync(source.Id, cancellationToken)).ToDictionary(link => link.Path, StringComparer.Ordinal);
        int created = 0, updated = 0, unchanged = 0, conflicts = 0, removed = 0;

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            links.TryGetValue(file.Path, out var link);
            var page = link is null ? null : await pages.FindAsync(link.PageId, cancellationToken);

            if (link is not null && page is not null && page.IsTrashed && link.State != GitDocumentLinkState.Removed)
            {
                // Someone trashed the page in the knowledge base: respect that.
                unchanged++;
                continue;
            }

            if (link is { State: GitDocumentLinkState.Synced } && page is not null && link.BlobSha == file.BlobSha)
            {
                unchanged++;
                continue;
            }

            if (link is { State: GitDocumentLinkState.Conflict })
            {
                conflicts++;
                continue;
            }

            if (link is { State: GitDocumentLinkState.Synced } && page is not null && ManagedMarkdown.HashManaged(page.Markdown) != link.ManagedHash)
            {
                link.MarkConflict(timeProvider.GetUtcNow());
                await pages.SaveChangesAsync(cancellationToken);
                conflicts++;
                continue;
            }

            string content;
            try
            {
                content = await reader.ReadFileAsync(source.Repository, head.CommitSha, file.Path, options.MaxFileBytes, cancellationToken);
            }
            catch (GitReadException exception) when (exception.Code is GitReadErrorCode.TooLarge or GitReadErrorCode.InvalidResponse or GitReadErrorCode.NotFound)
            {
                Skip(file.Path, exception.CodeName);
                continue;
            }

            var now = timeProvider.GetUtcNow();
            var title = TitleFor(file.Path, content);
            var summary = $"Gitea: {file.Path} @ {Short(head.CommitSha)}";
            if (page is null)
            {
                var markdown = ManagedMarkdown.Create(content);
                if (ManagedMarkdown.HashManaged(markdown) is not { } hash)
                {
                    // The file itself contains a reserved region marker (for example a page
                    // documenting the marker format): mirroring it would make the regions
                    // ambiguous, so it is skipped rather than stored half-valid.
                    Skip(file.Path, "ambiguous_markers");
                    continue;
                }

                var siblings = await pages.GetSiblingsAsync(source.WorkspaceId, root.Id, includeTrashed: false, cancellationToken);
                var newPage = Page.Create(
                    source.WorkspaceId, root.Id, siblings.Count == 0 ? SortKey.First() : SortKey.Next(siblings[^1].SortKey),
                    title, DocumentType.Reference, DocumentStatus.Active, markdown, actorId, now);
                pages.Add(newPage);
                pages.AddRevision(PageRevision.FromPage(newPage, summary));
                if (link is null)
                {
                    sources.AddLink(GitDocumentLink.Create(source.Id, file.Path, newPage.Id, file.BlobSha, hash, head.CommitSha, now));
                }
                else
                {
                    link.MarkSynced(newPage.Id, file.BlobSha, hash, head.CommitSha, now);
                }

                await pages.SaveChangesAsync(cancellationToken);
                created++;
                continue;
            }

            if (ManagedMarkdown.HashManaged(ManagedMarkdown.Create(content)) is null)
            {
                // A new version that contains a reserved marker: keep the page as it is.
                Skip(file.Path, "ambiguous_markers");
                continue;
            }

            var replaced = ManagedMarkdown.ReplaceManaged(page.Markdown, content);
            if (replaced is null || ManagedMarkdown.HashManaged(replaced) is not { } replacedHash)
            {
                link!.MarkConflict(now);
                await pages.SaveChangesAsync(cancellationToken);
                conflicts++;
                continue;
            }

            if (page.IsTrashed)
            {
                // The file came back after it had been removed from the repository.
                page.Restore(actorId, now);
            }

            page.Publish(title, replaced, page.DocumentType, page.DocumentStatus, actorId, now);
            pages.AddRevision(PageRevision.FromPage(page, summary));
            link!.MarkSynced(page.Id, file.BlobSha, replacedHash, head.CommitSha, now);
            await pages.SaveChangesAsync(cancellationToken);
            updated++;
        }

        // Files that disappeared from the repository. A file merely beyond the size or
        // count limits is not "removed", so nothing is trashed when the list is capped.
        var present = new HashSet<string>(files.Select(file => file.Path).Concat(oversized.Select(file => file.Path)), StringComparer.Ordinal);
        if (!capped)
        {
            foreach (var link in links.Values.Where(link => link.State != GitDocumentLinkState.Removed && !present.Contains(link.Path)))
            {
                var now = timeProvider.GetUtcNow();
                if (await pages.FindAsync(link.PageId, cancellationToken) is { IsTrashed: false } page)
                {
                    page.Trash(actorId, now, TrashRetention);
                }

                link.MarkRemoved(now);
                await pages.SaveChangesAsync(cancellationToken);
                removed++;
            }
        }

        var status = conflicts > 0 || skipped > 0 ? GitSyncStatus.Partial : GitSyncStatus.Succeeded;
        return new GitSyncResult(status, null, head.Branch, head.CommitSha, created, updated, unchanged, conflicts, removed, skipped)
        {
            SkippedFiles = skippedFiles
        };
    }

    private async Task<Page?> EnsureRootPageAsync(GitDocumentSource source, Guid actorId, CancellationToken cancellationToken)
    {
        if (source.RootPageId is { } rootId && await pages.FindAsync(rootId, cancellationToken) is { } existing)
        {
            return existing.IsTrashed ? null : existing;
        }

        var now = timeProvider.GetUtcNow();
        var siblings = await pages.GetSiblingsAsync(source.WorkspaceId, null, includeTrashed: false, cancellationToken);
        var root = Page.Create(
            source.WorkspaceId, null, siblings.Count == 0 ? SortKey.First() : SortKey.Next(siblings[^1].SortKey),
            PageTitle.Create($"Gitea · {source.Repository}"), DocumentType.WikiPage, DocumentStatus.Active,
            $"Documenten uit de Gitea-repository **{source.Repository}**, automatisch gesynchroniseerd. "
            + "Het brondeel van elke pagina beheer je in Gitea; eigen notities kan je hier toevoegen.\n",
            actorId, now);
        pages.Add(root);
        pages.AddRevision(PageRevision.FromPage(root, $"Gitea-bron {source.Repository} gekoppeld."));
        source.AttachRootPage(root.Id);
        await pages.SaveChangesAsync(cancellationToken);
        return root;
    }

    private async Task ObserveAsync(GitDocumentSource source, GitSyncResult result, string? correlationId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var registration = await dataSources.FindByKeyAsync(source.WorkspaceId, source.SourceKey, cancellationToken);
        if (registration is null)
        {
            registration = DataSource.Create(source.WorkspaceId, source.SourceKey, $"Gitea {source.Repository}", DataSourceKind.Gitea, 24, now);
            dataSources.Add(registration);
        }

        if (registration.Kind != DataSourceKind.Gitea || (registration.LastAttemptAt is { } last && now < last))
        {
            return;
        }

        var success = result.Status != GitSyncStatus.Failed;
        registration.Observe(
            success,
            success ? result.Created + result.Updated + result.Unchanged : null,
            success ? null : result.ErrorCode switch
            {
                "unauthorized" => "authentication",
                "unavailable" => "connectivity",
                "not_found" or "invalid_response" or "too_large" or "root_trashed" or "not_configured" => "validation",
                _ => "unexpected"
            },
            correlationId?.Length > 100 ? null : correlationId,
            now);
    }

    /// <summary>The first level-one heading, otherwise the file name without extension.</summary>
    internal static PageTitle TitleFor(string path, string content)
    {
        foreach (var line in content.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("# ", StringComparison.Ordinal) && TryTitle(trimmed[2..].Trim().Trim('#').Trim()) is { } heading)
            {
                return heading;
            }
        }

        var name = path[(path.LastIndexOf('/') + 1)..];
        var dot = name.LastIndexOf('.');
        return TryTitle(dot > 0 ? name[..dot] : name) ?? TryTitle(path) ?? PageTitle.Create("Document");
    }

    private static PageTitle? TryTitle(string value)
    {
        var candidate = value.Length > PageTitle.MaximumLength ? value[..PageTitle.MaximumLength] : value;
        try
        {
            return PageTitle.Create(candidate);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string Short(string? sha) => sha is { Length: >= 7 } ? sha[..7] : sha ?? "?";
}

using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Jobs;
using ItWorx.KnowledgeHub.Application.Jobs.UseCases;
using ItWorx.KnowledgeHub.Domain.Sources;

namespace ItWorx.KnowledgeHub.Application.Sources.UseCases;

public enum GitSourceStatus
{
    Success,
    Invalid,
    NotConfigured,
    RepositoryUnavailable,
    Duplicate,
    NotFound,
    VersionConflict,
    InvalidState
}

public sealed record GitSourceOutcome(GitSourceStatus Status, GitDocumentSource? Source, string? Error);

/// <summary>Administrator management of Gitea document sources (ADR-045).</summary>
public sealed class GitDocumentSourceAdministration(
    IGitDocumentSourceRepository sources,
    IGitRepositoryReader reader,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<GitSourceOutcome> CreateAsync(
        Guid workspaceId, string repository, string? branch, IReadOnlyList<string>? includePaths, Guid actorId, string? correlationId, CancellationToken cancellationToken)
    {
        if (!reader.IsConfigured)
        {
            return new GitSourceOutcome(GitSourceStatus.NotConfigured, null, "Gitea is niet geconfigureerd op de server.");
        }

        GitDocumentSource source;
        try
        {
            source = GitDocumentSource.Create(workspaceId, repository, branch, includePaths is { Count: > 0 } ? includePaths : null, actorId, timeProvider.GetUtcNow());
        }
        catch (ArgumentException exception)
        {
            return new GitSourceOutcome(GitSourceStatus.Invalid, null, exception.Message);
        }

        if (await sources.RepositoryExistsAsync(workspaceId, source.Repository, cancellationToken))
        {
            return new GitSourceOutcome(GitSourceStatus.Duplicate, null, "Deze repository is al gekoppeld.");
        }

        try
        {
            await reader.GetBranchHeadAsync(source.Repository, source.Branch, cancellationToken);
        }
        catch (GitReadException exception)
        {
            return new GitSourceOutcome(GitSourceStatus.RepositoryUnavailable, null, exception.Code switch
            {
                GitReadErrorCode.NotFound => "Repository of branch niet gevonden met het ingestelde token.",
                GitReadErrorCode.Unauthorized => "Het ingestelde Gitea-token heeft geen toegang.",
                _ => "Gitea is niet bereikbaar. Probeer het later opnieuw."
            });
        }

        sources.Add(source);
        auditEvents.Add(Audit(actorId, "gitea.source_added", source, $"Gitea-bron {source.Repository} toegevoegd ({string.Join(", ", source.IncludePaths)}).", correlationId));
        await sources.SaveAsync(cancellationToken);
        return new GitSourceOutcome(GitSourceStatus.Success, source, null);
    }

    public async Task<GitSourceOutcome> ConfigureAsync(
        Guid workspaceId, Guid sourceId, int expectedVersion, string? branch, IReadOnlyList<string>? includePaths, bool enabled, Guid actorId, string? correlationId, CancellationToken cancellationToken)
    {
        var source = await sources.FindAsync(workspaceId, sourceId, cancellationToken);
        if (source is null)
        {
            return new GitSourceOutcome(GitSourceStatus.NotFound, null, null);
        }

        if (source.Version != expectedVersion)
        {
            return new GitSourceOutcome(GitSourceStatus.VersionConflict, null, "De bron werd intussen gewijzigd. Laad opnieuw.");
        }

        try
        {
            source.Configure(branch, includePaths is { Count: > 0 } ? includePaths : null, enabled, timeProvider.GetUtcNow());
        }
        catch (ArgumentException exception)
        {
            return new GitSourceOutcome(GitSourceStatus.Invalid, null, exception.Message);
        }

        auditEvents.Add(Audit(actorId, "gitea.source_configured", source,
            $"Gitea-bron {source.Repository} {(enabled ? "ingeschakeld" : "uitgeschakeld")} ({string.Join(", ", source.IncludePaths)}).", correlationId));
        return await sources.SaveAsync(cancellationToken)
            ? new GitSourceOutcome(GitSourceStatus.Success, source, null)
            : new GitSourceOutcome(GitSourceStatus.VersionConflict, null, "De bron werd intussen gewijzigd. Laad opnieuw.");
    }

    /// <summary>Resolves a document in conflict: <paramref name="takeSource"/> replaces the
    /// knowledge-base edits with the repository version at the next sync; otherwise the
    /// page is detached and becomes an ordinary page that is never synced again.</summary>
    public async Task<GitSourceOutcome> ResolveAsync(
        Guid workspaceId, Guid sourceId, Guid pageId, bool takeSource, Guid actorId, string? correlationId, CancellationToken cancellationToken)
    {
        var source = await sources.FindAsync(workspaceId, sourceId, cancellationToken);
        var link = source is null ? null : await sources.FindLinkAsync(sourceId, pageId, cancellationToken);
        if (source is null || link is null)
        {
            return new GitSourceOutcome(GitSourceStatus.NotFound, null, null);
        }

        if (takeSource)
        {
            try
            {
                link.AcceptSource(timeProvider.GetUtcNow());
            }
            catch (InvalidOperationException exception)
            {
                return new GitSourceOutcome(GitSourceStatus.InvalidState, null, exception.Message);
            }

            auditEvents.Add(Audit(actorId, "gitea.document_take_source", source, $"{link.Path}: Gitea-versie wordt bij de volgende synchronisatie overgenomen.", correlationId));
        }
        else
        {
            sources.RemoveLink(link);
            auditEvents.Add(Audit(actorId, "gitea.document_detached", source, $"{link.Path}: pagina losgekoppeld van Gitea en verder als gewone pagina beheerd.", correlationId));
        }

        await sources.SaveAsync(cancellationToken);
        return new GitSourceOutcome(GitSourceStatus.Success, source, null);
    }

    private AuditEventRecord Audit(Guid actorId, string action, GitDocumentSource source, string summary, string? correlationId) =>
        new(AuditActorKind.User, actorId, Source: "web", Action: action, TargetType: "git_document_source",
            TargetId: source.Id.ToString(), Summary: summary, correlationId, timeProvider.GetUtcNow());
}

/// <summary>Queues syncs in the durable job queue: on request, and per interval for every
/// enabled source (as its creator, who must still be an administrator).</summary>
public sealed class GitDocumentSyncScheduler(
    IGitDocumentSourceRepository sources,
    QueueBackgroundJobUseCase queue,
    GitDocumentSyncOptions options)
{
    public async Task<EnqueueJobResult?> QueueNowAsync(Guid workspaceId, Guid sourceId, Guid actorId, string idempotencyKey, string? correlationId, CancellationToken cancellationToken)
    {
        var source = await sources.FindAsync(workspaceId, sourceId, cancellationToken);
        if (source is null)
        {
            return null;
        }

        return await queue.QueueGitDocumentSyncAsync(workspaceId, actorId, source.Id, idempotencyKey, correlationId, scheduled: false, cancellationToken);
    }

    public async Task<int> RunDueAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (options.IntervalHours <= 0)
        {
            return 0;
        }

        var queued = 0;
        var slotTicks = TimeSpan.FromHours(options.IntervalHours).Ticks;
        var slot = new DateTimeOffset(now.UtcTicks - (now.UtcTicks % slotTicks), TimeSpan.Zero);
        foreach (var source in await sources.ListEnabledAsync(cancellationToken))
        {
            string key;
            if (source.LastSyncedAt is { } last && last >= slot)
            {
                // Already tried in this slot. Retry early only after Gitea was unreachable
                // (15 min, 30 min, 1 h, 2 h); one key per failed attempt keeps it idempotent.
                if (source.RetryDueAt is not { } due || now < due)
                {
                    continue;
                }

                key = $"gitea-sync:{source.Id:N}:retry:{last.UtcDateTime:yyyyMMddTHHmmss}Z";
            }
            else
            {
                key = $"gitea-sync:{source.Id:N}:{slot:yyyyMMddTHHmm}Z";
            }

            var result = await queue.QueueGitDocumentSyncAsync(source.WorkspaceId, source.CreatedBy, source.Id, key, key, scheduled: true, cancellationToken);
            if (result.Status == EnqueueJobStatus.Created)
            {
                queued++;
            }
        }

        return queued;
    }
}

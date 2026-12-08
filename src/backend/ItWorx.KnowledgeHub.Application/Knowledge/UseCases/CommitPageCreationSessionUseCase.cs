using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Attachments;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Automation;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record CommitPageCreationSessionCommand(
    Guid WorkspaceId,
    Guid SessionId,
    string Title,
    string? DocumentType,
    string? Markdown,
    IReadOnlyList<string>? Tags,
    Guid ActorId,
    string? CorrelationId);

/// <summary>
/// Step 2 (and final step) of the staged page-creation flow
/// (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md) — the single explicit
/// publication action. Every attachment already uploaded into the session is already
/// a real, workspace-scoped <see cref="Domain.Attachments.AttachmentReference"/> with
/// a stable, already-correct URL in the submitted Markdown (no placeholder token to
/// rewrite); this use case only needs to move each staged
/// <see cref="Domain.Attachments.AttachmentUsage"/>'s ownership from the session to
/// the new page, in the exact same unit of work as the page's own creation.
///
/// Atomicity: every mutation below — the new <see cref="Page"/>, its
/// <see cref="PageRevision"/>, its <see cref="Domain.Knowledge.PageLink"/> rows, the
/// outbox message, every re-pointed <see cref="Domain.Attachments.AttachmentUsage"/>,
/// and the session's own status flip to <see cref="PageCreationSessionStatus.Committed"/>
/// — is staged against the *same* <c>DbContext</c> (all four repositories below are
/// thin façades over one scoped context) and committed by exactly one
/// <see cref="IPageRepository.SaveChangesAsync"/> call at the end. If anything before
/// that call throws, nothing above has reached the database yet; if the database
/// write itself fails, EF Core's own transaction guarantees nothing partial persists.
/// A second, racing commit of the same session fails with
/// <see cref="IPageRepository.ConcurrencyConflictException"/> (the session's own
/// optimistic-concurrency token), never a duplicate page or a silently-lost session.
/// </summary>
public sealed class CommitPageCreationSessionUseCase(
    IPageCreationSessionRepository sessions,
    IPageRepository pages,
    IAttachmentRepository attachments,
    LinkResolutionService linkResolution,
    IAuditEventRecorder auditEvents,
    IOutboxRepository outbox,
    TimeProvider timeProvider)
{
    public async Task<CreatePageResult> ExecuteAsync(CommitPageCreationSessionCommand command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var session = await sessions.FindAsync(command.WorkspaceId, command.SessionId, cancellationToken);
        if (session is null)
        {
            return CreatePageResult.Failure(PageOperationStatus.NotFound);
        }

        if (!session.IsOpen || session.IsExpired(now))
        {
            return CreatePageResult.Failure(
                PageOperationStatus.ConcurrencyConflict,
                ["De sessie is niet meer open (al gepubliceerd, verwijderd of verlopen). Begin opnieuw."]);
        }

        PageTitle title;
        try
        {
            title = PageTitle.Create(command.Title);
        }
        catch (ArgumentException ex)
        {
            return CreatePageResult.Failure(PageOperationStatus.ValidationFailed, [ex.Message]);
        }

        var markdown = command.Markdown ?? string.Empty;
        var documentType = DocumentType.WikiPage;
        if (!string.IsNullOrWhiteSpace(command.DocumentType)
            && Enum.TryParse<DocumentType>(command.DocumentType, ignoreCase: true, out var parsed))
        {
            documentType = parsed;
        }

        var siblings = await pages.GetSiblingsAsync(
            command.WorkspaceId, session.ParentPageId, includeTrashed: false, cancellationToken);
        var sortKey = siblings.Count == 0 ? SortKey.First() : SortKey.Next(siblings[^1].SortKey);

        var page = Page.Create(
            command.WorkspaceId, session.ParentPageId, sortKey, title, documentType, markdown, command.ActorId, now);

        if (command.Tags is { Count: > 0 })
        {
            page.ReplaceTags(command.Tags);
        }

        var resolution = await linkResolution.ResolveAsync(
            command.WorkspaceId, page.Id, page.CurrentRevisionNumber, markdown, cancellationToken);

        pages.Add(page);
        pages.ReplaceLinks(page.Id, resolution.Links);
        pages.AddRevision(PageRevision.FromPage(page, changeSummary: "Pagina aangemaakt."));

        outbox.Add(OutboxMessage.Create(
            "page.created.v1", "page", page.Id.ToString(),
            JsonSerializer.Serialize(new { pageId = page.Id, title = title.Value, documentType = documentType.ToString() }),
            now));

        // The atomic heart of the fix for audit finding H1: every attachment staged
        // into this session moves to the new page in the same tracked unit of work as
        // the page insert above — never a separate call, never a separate transaction.
        var stagedUsages = await attachments.GetUsagesForStagingSessionAsync(session.Id, cancellationToken);
        foreach (var usage in stagedUsages)
        {
            usage.AttachToPage(page.Id);
        }

        session.MarkCommitted(page.Id, now);

        try
        {
            await pages.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            // The session's own xmin moved underneath us — another request already
            // committed or discarded it (or this is a stale retry racing a fresher
            // one). Never a duplicate page: SaveChangesAsync raised before any row for
            // *this* attempt was durably written.
            return CreatePageResult.Failure(
                PageOperationStatus.ConcurrencyConflict,
                ["De sessie is intussen door een andere aanvraag afgerond."]);
        }

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                command.ActorId,
                Source: "web",
                Action: "page.created",
                TargetType: "page",
                TargetId: page.Id.ToString(),
                Summary: $"Pagina '{title.Value}' aangemaakt (via staging-sessie {session.Id}, {stagedUsages.Count} bijlage(n) meegenomen).",
                command.CorrelationId,
                now),
            cancellationToken);

        var etag = await pages.GetETagAsync(page.Id, cancellationToken);
        return CreatePageResult.Success(page.Id, etag!);
    }
}

using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record RestorePageRevisionCommand(
    Guid PageId,
    long RevisionNumber,
    string ExpectedETag,
    Guid ActorId,
    string? CorrelationId);

/// <summary>
/// Restoring a past revision never rewrites history: it publishes a *new* current
/// revision whose content matches the chosen past snapshot (docs/07-domain-model.md —
/// "Restoring creates a new revision"). The current state right before this call is
/// itself preserved as its own immutable revision, so nothing is ever lost
/// (docs/27-acceptance-matrix.md, M3-A02).
/// </summary>
public sealed class RestorePageRevisionUseCase(
    IPageRepository pages,
    LinkResolutionService linkResolution,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<PageOperationResult> ExecuteAsync(RestorePageRevisionCommand command, CancellationToken cancellationToken)
    {
        var page = await pages.FindForUpdateAsync(command.PageId, command.ExpectedETag, cancellationToken);
        if (page is null)
        {
            return PageOperationResult.Failure(PageOperationStatus.NotFound);
        }

        if (page.IsTrashed)
        {
            return PageOperationResult.Failure(PageOperationStatus.Trashed);
        }

        var target = await pages.GetRevisionAsync(command.PageId, command.RevisionNumber, cancellationToken);
        if (target is null)
        {
            return PageOperationResult.Failure(PageOperationStatus.NotFound, ["Revisie niet gevonden."]);
        }

        PageTitle title;
        try
        {
            title = PageTitle.Create(target.Title);
        }
        catch (ArgumentException ex)
        {
            return PageOperationResult.Failure(PageOperationStatus.ValidationFailed, [ex.Message]);
        }

        var now = timeProvider.GetUtcNow();

        try
        {
            page.Publish(title, target.Markdown, target.DocumentType, target.DocumentStatus, command.ActorId, now);
        }
        catch (InvalidOperationException ex)
        {
            return PageOperationResult.Failure(PageOperationStatus.Trashed, [ex.Message]);
        }

        var resolution = await linkResolution.ResolveAsync(
            page.WorkspaceId, page.Id, page.CurrentRevisionNumber, target.Markdown, cancellationToken);

        pages.ReplaceLinks(page.Id, resolution.Links);
        pages.AddRevision(PageRevision.FromPage(
            page, changeSummary: $"Hersteld van revisie {target.RevisionNumber}."));

        try
        {
            await pages.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return PageOperationResult.Failure(PageOperationStatus.ConcurrencyConflict);
        }

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                command.ActorId,
                Source: "web",
                Action: "page.revision_restored",
                TargetType: "page",
                TargetId: page.Id.ToString(),
                Summary: $"Pagina '{title.Value}' hersteld naar revisie {target.RevisionNumber} (nieuwe revisie {page.CurrentRevisionNumber}).",
                command.CorrelationId,
                now),
            cancellationToken);

        var etag = await pages.GetETagAsync(page.Id, cancellationToken);
        return PageOperationResult.Success(etag!);
    }
}

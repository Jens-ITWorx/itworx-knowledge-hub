using ItWorx.KnowledgeHub.Application.Audit;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record ReviewPageCommand(Guid PageId, string ExpectedETag, Guid ActorId, string? CorrelationId);

/// <summary>
/// Confirms that the caller checked the page's current revision (M10 L08, M10-A04).
/// The page ETag binds the review to the exact version the reviewer read: if anyone
/// published a newer revision in the meantime, the stale ETag is rejected (412), so a
/// review can never certify text the reviewer has not seen. No revision is created.
/// </summary>
public sealed class ReviewPageUseCase(IPageRepository pages, IAuditEventRecorder auditEvents, TimeProvider timeProvider)
{
    public async Task<PageOperationResult> ExecuteAsync(ReviewPageCommand command, CancellationToken cancellationToken)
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

        var now = timeProvider.GetUtcNow();
        page.MarkReviewed(command.ActorId, now);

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
                Action: "page.reviewed",
                TargetType: "page",
                TargetId: page.Id.ToString(),
                Summary: $"Inhoud gecontroleerd (revisie {page.CurrentRevisionNumber}).",
                command.CorrelationId,
                now),
            cancellationToken);

        var etag = await pages.GetETagAsync(page.Id, cancellationToken);
        return PageOperationResult.Success(etag!);
    }
}

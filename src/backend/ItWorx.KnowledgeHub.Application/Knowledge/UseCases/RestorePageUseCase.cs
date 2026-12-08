using ItWorx.KnowledgeHub.Application.Audit;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record RestorePageCommand(Guid PageId, string ExpectedETag, Guid ActorId, string? CorrelationId);

public sealed class RestorePageUseCase(IPageRepository pages, IAuditEventRecorder auditEvents, TimeProvider timeProvider)
{
    public async Task<PageOperationResult> ExecuteAsync(RestorePageCommand command, CancellationToken cancellationToken)
    {
        var page = await pages.FindForUpdateAsync(command.PageId, command.ExpectedETag, cancellationToken);
        if (page is null)
        {
            return PageOperationResult.Failure(PageOperationStatus.NotFound);
        }

        var now = timeProvider.GetUtcNow();
        page.Restore(command.ActorId, now);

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
                Action: "page.restored",
                TargetType: "page",
                TargetId: page.Id.ToString(),
                Summary: "Pagina hersteld uit prullenbak.",
                command.CorrelationId,
                now),
            cancellationToken);

        var etag = await pages.GetETagAsync(page.Id, cancellationToken);
        return PageOperationResult.Success(etag!);
    }
}

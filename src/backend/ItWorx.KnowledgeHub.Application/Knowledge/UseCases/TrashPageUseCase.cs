using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Automation;
using ItWorx.KnowledgeHub.Domain.Automation;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record TrashPageCommand(Guid PageId, string ExpectedETag, Guid ActorId, string? CorrelationId);

/// <summary>Default retention before an administrative purge becomes possible
/// (M3 — trash retention and purge are not implemented until then, but the timestamp is
/// recorded now so nothing needs a later data migration).</summary>
public sealed class TrashPageUseCase(
    IPageRepository pages, IAuditEventRecorder auditEvents, IOutboxRepository outbox, TimeProvider timeProvider)
{
    private static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    public async Task<PageOperationResult> ExecuteAsync(TrashPageCommand command, CancellationToken cancellationToken)
    {
        var page = await pages.FindForUpdateAsync(command.PageId, command.ExpectedETag, cancellationToken);
        if (page is null)
        {
            return PageOperationResult.Failure(PageOperationStatus.NotFound);
        }

        var now = timeProvider.GetUtcNow();
        page.Trash(command.ActorId, now, Retention);

        outbox.Add(OutboxMessage.Create(
            "page.trashed.v1", "page", page.Id.ToString(), JsonSerializer.Serialize(new { pageId = page.Id }), now));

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
                Action: "page.trashed",
                TargetType: "page",
                TargetId: page.Id.ToString(),
                Summary: "Pagina naar prullenbak verplaatst.",
                command.CorrelationId,
                now),
            cancellationToken);

        var etag = await pages.GetETagAsync(page.Id, cancellationToken);
        return PageOperationResult.Success(etag!);
    }
}

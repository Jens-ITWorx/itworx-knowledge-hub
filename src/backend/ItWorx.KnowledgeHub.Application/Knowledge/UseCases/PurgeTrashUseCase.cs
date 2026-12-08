using ItWorx.KnowledgeHub.Application.Audit;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record PurgeTrashCommand(Guid WorkspaceId, Guid ActorId, string? CorrelationId);

public sealed record PurgeTrashResult(int PurgedCount);

/// <summary>
/// The explicit administrative purge (docs/09-data-safety: "never permanently delete
/// user content through a normal UI flow... explicit administrative purge"). Only
/// removes pages already in the trash whose retention window
/// (<c>Page.PurgeAfter</c>, set when trashed) has elapsed — never an ordinary trashed
/// page still within its retention window, and never a page that was never trashed.
/// </summary>
public sealed class PurgeTrashUseCase(IPageRepository pages, IAuditEventRecorder auditEvents, TimeProvider timeProvider)
{
    public async Task<PurgeTrashResult> ExecuteAsync(PurgeTrashCommand command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var purgedCount = await pages.PurgeEligibleTrashedPagesAsync(command.WorkspaceId, now, cancellationToken);

        if (purgedCount > 0)
        {
            await auditEvents.RecordAsync(
                new AuditEventRecord(
                    AuditActorKind.User,
                    command.ActorId,
                    Source: "web",
                    Action: "page.trash_purged",
                    TargetType: "workspace",
                    TargetId: command.WorkspaceId.ToString(),
                    Summary: $"{purgedCount} pagina('s) definitief verwijderd uit de prullenbak.",
                    command.CorrelationId,
                    now),
                cancellationToken);
        }

        return new PurgeTrashResult(purgedCount);
    }
}

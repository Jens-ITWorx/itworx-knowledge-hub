using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Runbooks.UseCases;

public sealed record ValidateRunbookCommand(Guid RunbookId, string ExpectedETag, Guid ActorId, string? CorrelationId);

/// <summary>Marks a runbook validated against its *current* page revision
/// (docs/16-runbooks-and-adrs.md: "Marking a runbook validated requires: permission;
/// current revision; validator; time"). The platform never executes the runbook's
/// steps — this only records that a human reviewed them.</summary>
public sealed class ValidateRunbookUseCase(
    IRunbookRepository runbooks,
    IPageRepository pages,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<OperationResult> ExecuteAsync(ValidateRunbookCommand command, CancellationToken cancellationToken)
    {
        var runbook = await runbooks.FindForUpdateAsync(command.RunbookId, command.ExpectedETag, cancellationToken);
        if (runbook is null)
        {
            return OperationResult.Failure(OperationStatus.NotFound);
        }

        var page = await pages.FindAsync(runbook.PageId, cancellationToken);
        if (page is null)
        {
            return OperationResult.Failure(OperationStatus.NotFound);
        }

        var now = timeProvider.GetUtcNow();
        runbook.Validate(command.ActorId, page.CurrentRevisionNumber, now);

        try
        {
            await runbooks.SaveChangesAsync(cancellationToken);
        }
        catch (Common.ConcurrencyConflictException)
        {
            return OperationResult.Failure(OperationStatus.ConcurrencyConflict);
        }

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User, command.ActorId, Source: "web", Action: "runbook.validated",
                TargetType: "runbook", TargetId: runbook.Id.ToString(),
                Summary: $"Runbook gevalideerd tegen revisie {page.CurrentRevisionNumber}.", command.CorrelationId, now),
            cancellationToken);

        var etag = await runbooks.GetETagAsync(runbook.Id, cancellationToken);
        return OperationResult.Success(etag);
    }
}

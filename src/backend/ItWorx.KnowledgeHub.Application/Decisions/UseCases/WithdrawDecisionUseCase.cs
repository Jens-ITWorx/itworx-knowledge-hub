using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;

namespace ItWorx.KnowledgeHub.Application.Decisions.UseCases;

public sealed record WithdrawDecisionCommand(Guid DecisionId, string ExpectedETag, Guid ActorId, string? CorrelationId);

public sealed class WithdrawDecisionUseCase(
    IDecisionRepository decisions,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<OperationResult> ExecuteAsync(WithdrawDecisionCommand command, CancellationToken cancellationToken)
    {
        var decision = await decisions.FindForUpdateAsync(command.DecisionId, command.ExpectedETag, cancellationToken);
        if (decision is null)
        {
            return OperationResult.Failure(OperationStatus.NotFound);
        }

        var now = timeProvider.GetUtcNow();

        try
        {
            decision.Withdraw(now);
        }
        catch (InvalidOperationException ex)
        {
            return OperationResult.Failure(OperationStatus.InvalidTransition, [ex.Message]);
        }

        try
        {
            await decisions.SaveChangesAsync(cancellationToken);
        }
        catch (Common.ConcurrencyConflictException)
        {
            return OperationResult.Failure(OperationStatus.ConcurrencyConflict);
        }

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User, command.ActorId, Source: "web", Action: "decision.withdrawn",
                TargetType: "decision", TargetId: decision.Id.ToString(),
                Summary: $"ADR-{decision.DecisionNumber} ingetrokken.", command.CorrelationId, now),
            cancellationToken);

        var etag = await decisions.GetETagAsync(decision.Id, cancellationToken);
        return OperationResult.Success(etag);
    }
}

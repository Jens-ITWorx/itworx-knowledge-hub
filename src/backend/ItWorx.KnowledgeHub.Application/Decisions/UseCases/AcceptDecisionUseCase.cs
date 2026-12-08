using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;

namespace ItWorx.KnowledgeHub.Application.Decisions.UseCases;

public sealed record AcceptDecisionCommand(Guid DecisionId, string ExpectedETag, Guid ActorId, string? CorrelationId);

/// <summary>Accepting a decision that itself names an earlier one to supersede
/// (docs/16-runbooks-and-adrs.md — "An accepted ADR can be superseded only by another
/// accepted ADR") atomically flips that earlier, currently-accepted decision to
/// Superseded and links both records bidirectionally.</summary>
public sealed class AcceptDecisionUseCase(
    IDecisionRepository decisions,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<OperationResult> ExecuteAsync(AcceptDecisionCommand command, CancellationToken cancellationToken)
    {
        var decision = await decisions.FindForUpdateAsync(command.DecisionId, command.ExpectedETag, cancellationToken);
        if (decision is null)
        {
            return OperationResult.Failure(OperationStatus.NotFound);
        }

        var now = timeProvider.GetUtcNow();

        try
        {
            decision.Accept(now);
        }
        catch (InvalidOperationException ex)
        {
            return OperationResult.Failure(OperationStatus.InvalidTransition, [ex.Message]);
        }

        if (decision.SupersedesDecisionId is { } supersedesId)
        {
            var target = await decisions.FindAsync(supersedesId, cancellationToken);
            if (target is null || target.Status != Domain.Decisions.DecisionStatus.Accepted)
            {
                return OperationResult.Failure(
                    OperationStatus.ValidationFailed,
                    ["De te vervangen beslissing moet momenteel geaccepteerd zijn."]);
            }

            target.MarkSupersededBy(decision.Id, now);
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
                AuditActorKind.User, command.ActorId, Source: "web", Action: "decision.accepted",
                TargetType: "decision", TargetId: decision.Id.ToString(),
                Summary: $"ADR-{decision.DecisionNumber} geaccepteerd.", command.CorrelationId, now),
            cancellationToken);

        var etag = await decisions.GetETagAsync(decision.Id, cancellationToken);
        return OperationResult.Success(etag);
    }
}

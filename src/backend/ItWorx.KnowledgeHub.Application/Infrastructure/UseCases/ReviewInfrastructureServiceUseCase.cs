using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Infrastructure;

namespace ItWorx.KnowledgeHub.Application.Infrastructure.UseCases;

public enum InfrastructureServiceReviewDecision
{
    Accept,
    Reject
}

public sealed record ReviewInfrastructureServiceCommand(
    Guid WorkspaceId,
    Guid ServiceId,
    InfrastructureServiceReviewDecision Decision,
    string? Reason,
    Guid ActorId,
    string? CorrelationId);

public sealed class ReviewInfrastructureServiceUseCase(
    IInfrastructureRepository infrastructure,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<OperationResultValue<InventoryPresence>> ExecuteAsync(
        ReviewInfrastructureServiceCommand command,
        CancellationToken cancellationToken)
    {
        var service = await infrastructure.FindServiceForReviewAsync(
            command.WorkspaceId, command.ServiceId, cancellationToken);
        if (service is null)
        {
            return OperationResultValue.Failure<InventoryPresence>(OperationStatus.NotFound);
        }

        var targetPresence = command.Decision == InfrastructureServiceReviewDecision.Accept
            ? InventoryPresence.Present
            : InventoryPresence.Archived;
        if (service.Presence == targetPresence)
        {
            return OperationResultValue.Success(targetPresence);
        }

        if (service.Presence != InventoryPresence.Proposed)
        {
            return OperationResultValue.Failure<InventoryPresence>(
                OperationStatus.ValidationFailed,
                ["Alleen een voorgestelde service kan worden bevestigd of afgewezen."]);
        }

        if (command.Reason?.Trim().Length > 500)
        {
            return OperationResultValue.Failure<InventoryPresence>(
                OperationStatus.ValidationFailed,
                ["De reden mag maximaal 500 tekens bevatten."]);
        }

        if (command.Decision == InfrastructureServiceReviewDecision.Accept)
        {
            service.Confirm();
        }
        else
        {
            service.Reject();
        }

        await infrastructure.SaveChangesAsync(cancellationToken);
        var accepted = command.Decision == InfrastructureServiceReviewDecision.Accept;
        var decision = accepted ? "bevestigd" : "afgewezen";
        var reason = string.IsNullOrWhiteSpace(command.Reason) ? string.Empty : $" Reden: {command.Reason.Trim()}";
        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                command.ActorId,
                "web",
                accepted ? "infrastructure.service-accepted" : "infrastructure.service-rejected",
                "service",
                service.Id.ToString(),
                $"Voorgestelde service '{service.SourceKey}' is {decision}.{reason}",
                command.CorrelationId,
                timeProvider.GetUtcNow()),
            cancellationToken);

        return OperationResultValue.Success(service.Presence);
    }
}

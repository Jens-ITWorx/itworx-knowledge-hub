using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Domain.Runbooks;

namespace ItWorx.KnowledgeHub.Application.Runbooks.UseCases;

public sealed record UpdateRunbookProfileCommand(
    Guid RunbookId,
    Guid Owner,
    string RiskLevel,
    string Status,
    bool RequiresMaintenanceWindow,
    int? EstimatedDurationMinutes,
    string? ReviewDueAt,
    string ExpectedETag,
    Guid ActorId,
    string? CorrelationId);

public sealed class UpdateRunbookProfileUseCase(
    IRunbookRepository runbooks,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<OperationResult> ExecuteAsync(UpdateRunbookProfileCommand command, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<RunbookRiskLevel>(command.RiskLevel, ignoreCase: true, out var riskLevel))
        {
            return OperationResult.Failure(OperationStatus.ValidationFailed, ["Onbekend risiconiveau."]);
        }

        if (!Enum.TryParse<RunbookStatus>(command.Status, ignoreCase: true, out var status))
        {
            return OperationResult.Failure(OperationStatus.ValidationFailed, ["Onbekende status."]);
        }

        DateTimeOffset? reviewDueAt = null;
        if (!string.IsNullOrWhiteSpace(command.ReviewDueAt))
        {
            if (!DateTimeOffset.TryParse(command.ReviewDueAt, out var parsed))
            {
                return OperationResult.Failure(OperationStatus.ValidationFailed, ["Ongeldige revisiedatum."]);
            }

            reviewDueAt = parsed;
        }

        var runbook = await runbooks.FindForUpdateAsync(command.RunbookId, command.ExpectedETag, cancellationToken);
        if (runbook is null)
        {
            return OperationResult.Failure(OperationStatus.NotFound);
        }

        var now = timeProvider.GetUtcNow();
        runbook.UpdateProfile(
            command.Owner, riskLevel, status, command.RequiresMaintenanceWindow, command.EstimatedDurationMinutes,
            reviewDueAt, now);

        try
        {
            await runbooks.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return OperationResult.Failure(OperationStatus.ConcurrencyConflict);
        }

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User, command.ActorId, Source: "web", Action: "runbook.profile_updated",
                TargetType: "runbook", TargetId: runbook.Id.ToString(),
                Summary: "Runbookprofiel bijgewerkt.", command.CorrelationId, now),
            cancellationToken);

        var etag = await runbooks.GetETagAsync(runbook.Id, cancellationToken);
        return OperationResult.Success(etag);
    }
}

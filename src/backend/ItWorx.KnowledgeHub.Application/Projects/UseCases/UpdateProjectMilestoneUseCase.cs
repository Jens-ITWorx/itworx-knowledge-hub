using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Domain.Projects;

namespace ItWorx.KnowledgeHub.Application.Projects.UseCases;

public sealed record UpdateProjectMilestoneCommand(
    Guid MilestoneId,
    string Name,
    string? TargetDate,
    string Summary,
    string SuccessCriteria,
    string State,
    string ExpectedETag,
    Guid ActorId,
    string? CorrelationId);

public sealed class UpdateProjectMilestoneUseCase(
    IProjectRepository projects,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<OperationResult> ExecuteAsync(UpdateProjectMilestoneCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Name))
        {
            return OperationResult.Failure(OperationStatus.ValidationFailed, ["Naam is verplicht."]);
        }

        if (!Enum.TryParse<ProjectMilestoneState>(command.State, ignoreCase: true, out var state))
        {
            return OperationResult.Failure(OperationStatus.ValidationFailed, ["Onbekende status."]);
        }

        DateOnly? targetDate = null;
        if (!string.IsNullOrWhiteSpace(command.TargetDate))
        {
            if (!DateOnly.TryParse(command.TargetDate, out var parsed))
            {
                return OperationResult.Failure(OperationStatus.ValidationFailed, ["Ongeldige datum."]);
            }

            targetDate = parsed;
        }

        var milestone = await projects.FindMilestoneForUpdateAsync(command.MilestoneId, command.ExpectedETag, cancellationToken);
        if (milestone is null)
        {
            return OperationResult.Failure(OperationStatus.NotFound);
        }

        var now = timeProvider.GetUtcNow();
        milestone.UpdateDetails(command.Name, targetDate, command.Summary, command.SuccessCriteria, now);
        milestone.ChangeState(state, now);

        try
        {
            await projects.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return OperationResult.Failure(OperationStatus.ConcurrencyConflict);
        }

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User, command.ActorId, Source: "web", Action: "project.milestone_updated",
                TargetType: "project", TargetId: milestone.ProjectId.ToString(),
                Summary: $"Mijlpaal '{milestone.Name}' bijgewerkt.", command.CorrelationId, now),
            cancellationToken);

        var etag = await projects.GetMilestoneETagAsync(milestone.Id, cancellationToken);
        return OperationResult.Success(etag);
    }
}

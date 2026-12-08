using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Domain.Projects;

namespace ItWorx.KnowledgeHub.Application.Projects.UseCases;

public sealed record CreateProjectMilestoneCommand(
    Guid ProjectId, string Name, string? TargetDate, string Summary, string SuccessCriteria, Guid ActorId, string? CorrelationId);

public sealed class CreateProjectMilestoneUseCase(
    IProjectRepository projects,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<OperationResultValue<Guid>> ExecuteAsync(CreateProjectMilestoneCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Name))
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, ["Naam is verplicht."]);
        }

        DateOnly? targetDate = null;
        if (!string.IsNullOrWhiteSpace(command.TargetDate))
        {
            if (!DateOnly.TryParse(command.TargetDate, out var parsed))
            {
                return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, ["Ongeldige datum."]);
            }

            targetDate = parsed;
        }

        var project = await projects.FindAsync(command.ProjectId, cancellationToken);
        if (project is null)
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.NotFound);
        }

        var existing = await projects.GetMilestonesAsync(command.ProjectId, cancellationToken);
        var sortKey = existing.Count == 0 ? SortKey.First() : SortKey.Next(existing[^1].SortKey);

        var now = timeProvider.GetUtcNow();
        var milestone = ProjectMilestone.Create(
            command.ProjectId, command.Name, sortKey, targetDate, command.Summary, command.SuccessCriteria, now);

        projects.AddMilestone(milestone);
        await projects.SaveChangesAsync(cancellationToken);

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User, command.ActorId, Source: "web", Action: "project.milestone_created",
                TargetType: "project", TargetId: project.Id.ToString(),
                Summary: $"Mijlpaal '{milestone.Name}' toegevoegd.", command.CorrelationId, now),
            cancellationToken);

        return OperationResultValue.Success(milestone.Id);
    }
}

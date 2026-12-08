using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Domain.Projects;

namespace ItWorx.KnowledgeHub.Application.Projects.UseCases;

public sealed record CreateProjectCommand(
    Guid WorkspaceId,
    string Name,
    string Summary,
    string Priority,
    string CurrentStateMarkdown,
    Guid OwnerId,
    Guid ActorId,
    string? CorrelationId);

public sealed class CreateProjectUseCase(
    IProjectRepository projects,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<OperationResultValue<Guid>> ExecuteAsync(CreateProjectCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Name))
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, ["Naam is verplicht."]);
        }

        if (!Enum.TryParse<ProjectPriority>(command.Priority, ignoreCase: true, out var priority))
        {
            priority = ProjectPriority.Medium;
        }

        var now = timeProvider.GetUtcNow();
        var project = Project.Create(
            command.WorkspaceId, command.Name, command.Summary, priority, command.CurrentStateMarkdown,
            command.OwnerId, command.ActorId, now);

        if (await projects.SlugExistsAsync(command.WorkspaceId, project.Slug, excludingProjectId: null, cancellationToken))
        {
            return OperationResultValue.Failure<Guid>(
                OperationStatus.ValidationFailed, ["Er bestaat al een project met een vergelijkbare naam."]);
        }

        projects.Add(project);
        await projects.SaveChangesAsync(cancellationToken);

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User, command.ActorId, Source: "web", Action: "project.created",
                TargetType: "project", TargetId: project.Id.ToString(),
                Summary: $"Project '{project.Name}' aangemaakt.", command.CorrelationId, now),
            cancellationToken);

        var etag = await projects.GetETagAsync(project.Id, cancellationToken);
        return OperationResultValue.Success(project.Id, etag);
    }
}

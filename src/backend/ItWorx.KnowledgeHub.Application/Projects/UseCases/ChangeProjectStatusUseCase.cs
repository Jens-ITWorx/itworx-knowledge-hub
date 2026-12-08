using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Automation;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Projects;

namespace ItWorx.KnowledgeHub.Application.Projects.UseCases;

public sealed record ChangeProjectStatusCommand(
    Guid ProjectId, string NewStatus, string ExpectedETag, Guid ActorId, string? CorrelationId);

public sealed class ChangeProjectStatusUseCase(
    IProjectRepository projects,
    IAuditEventRecorder auditEvents,
    IOutboxRepository outbox,
    TimeProvider timeProvider)
{
    public async Task<OperationResult> ExecuteAsync(ChangeProjectStatusCommand command, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ProjectLifecycleStatus>(command.NewStatus, ignoreCase: true, out var newStatus))
        {
            return OperationResult.Failure(OperationStatus.ValidationFailed, ["Onbekende status."]);
        }

        var project = await projects.FindForUpdateAsync(command.ProjectId, command.ExpectedETag, cancellationToken);
        if (project is null)
        {
            return OperationResult.Failure(OperationStatus.NotFound);
        }

        var previousStatus = project.Status;
        var changeTime = timeProvider.GetUtcNow();

        try
        {
            project.ChangeStatus(newStatus, command.ActorId, changeTime);
        }
        catch (InvalidOperationException ex)
        {
            return OperationResult.Failure(OperationStatus.InvalidTransition, [ex.Message]);
        }

        outbox.Add(OutboxMessage.Create(
            "project.updated.v1", "project", project.Id.ToString(),
            JsonSerializer.Serialize(new { projectId = project.Id, status = newStatus.ToString() }),
            changeTime));

        try
        {
            await projects.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return OperationResult.Failure(OperationStatus.ConcurrencyConflict);
        }

        var now = timeProvider.GetUtcNow();
        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User, command.ActorId, Source: "web", Action: "project.status_changed",
                TargetType: "project", TargetId: project.Id.ToString(),
                Summary: $"Projectstatus gewijzigd van {previousStatus} naar {newStatus}.", command.CorrelationId, now),
            cancellationToken);

        var etag = await projects.GetETagAsync(project.Id, cancellationToken);
        return OperationResult.Success(etag);
    }
}

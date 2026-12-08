using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Domain.Projects;

namespace ItWorx.KnowledgeHub.Application.Projects.UseCases;

public sealed record UpdateProjectCommand(
    Guid ProjectId,
    string Name,
    string Summary,
    string Priority,
    string CurrentStateMarkdown,
    Guid OwnerId,
    string? StartDate,
    string? TargetDate,
    string? CompletionDate,
    string? RepositoryUrl,
    string? LiveUrl,
    string? DocumentationUrl,
    string? IssueTrackerUrl,
    IReadOnlyList<string>? Technologies,
    string ExpectedETag,
    Guid ActorId,
    string? CorrelationId);

public sealed class UpdateProjectUseCase(
    IProjectRepository projects,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<OperationResult> ExecuteAsync(UpdateProjectCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Name))
        {
            return OperationResult.Failure(OperationStatus.ValidationFailed, ["Naam is verplicht."]);
        }

        if (!Enum.TryParse<ProjectPriority>(command.Priority, ignoreCase: true, out var priority))
        {
            return OperationResult.Failure(OperationStatus.ValidationFailed, ["Onbekende prioriteit."]);
        }

        if (!TryParseDate(command.StartDate, out var startDate)
            || !TryParseDate(command.TargetDate, out var targetDate)
            || !TryParseDate(command.CompletionDate, out var completionDate))
        {
            return OperationResult.Failure(OperationStatus.ValidationFailed, ["Ongeldige datum."]);
        }

        var project = await projects.FindForUpdateAsync(command.ProjectId, command.ExpectedETag, cancellationToken);
        if (project is null)
        {
            return OperationResult.Failure(OperationStatus.NotFound);
        }

        if (await projects.SlugExistsAsync(project.WorkspaceId, Domain.Knowledge.PageSlug.FromTitle(command.Name).Value, project.Id, cancellationToken))
        {
            return OperationResult.Failure(
                OperationStatus.ValidationFailed, ["Er bestaat al een project met een vergelijkbare naam."]);
        }

        var now = timeProvider.GetUtcNow();
        project.UpdateDetails(
            command.Name, command.Summary, priority, command.CurrentStateMarkdown, command.OwnerId,
            startDate, targetDate, completionDate,
            command.RepositoryUrl, command.LiveUrl, command.DocumentationUrl, command.IssueTrackerUrl,
            command.ActorId, now);

        if (command.Technologies is not null)
        {
            project.ReplaceTechnologies(command.Technologies);
        }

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
                AuditActorKind.User, command.ActorId, Source: "web", Action: "project.updated",
                TargetType: "project", TargetId: project.Id.ToString(),
                Summary: $"Project '{project.Name}' bijgewerkt.", command.CorrelationId, now),
            cancellationToken);

        var etag = await projects.GetETagAsync(project.Id, cancellationToken);
        return OperationResult.Success(etag);
    }

    private static bool TryParseDate(string? value, out DateOnly? result)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            result = null;
            return true;
        }

        if (DateOnly.TryParse(value, out var parsed))
        {
            result = parsed;
            return true;
        }

        result = null;
        return false;
    }
}

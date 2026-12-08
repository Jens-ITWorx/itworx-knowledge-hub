using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Automation;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Projects;

namespace ItWorx.KnowledgeHub.Application.Projects.UseCases;

public sealed record CreateProjectUpdateCommand(
    Guid ProjectId,
    string Category,
    string Title,
    string SummaryMarkdown,
    string VerificationStatus,
    string? OccurredAt,
    string? CommitSha,
    string? ReleaseTag,
    string? IssueIdentifier,
    string? Url,
    Guid? PageId,
    Guid? DecisionRecordId,
    Guid? MilestoneId,
    Guid? AttachmentReferenceId,
    Guid? SupersedesUpdateId,
    Guid ActorId,
    string? CorrelationId);

/// <summary>Creates a new, immutable timeline entry. When
/// <see cref="CreateProjectUpdateCommand.SupersedesUpdateId"/> is set, the earlier
/// update is marked <c>Superseded</c> — never rewritten or deleted
/// (docs/15-project-hub.md: "Corrections append; they do not rewrite historical
/// audit.").</summary>
public sealed class CreateProjectUpdateUseCase(
    IProjectRepository projects,
    IAuditEventRecorder auditEvents,
    IOutboxRepository outbox,
    TimeProvider timeProvider)
{
    public async Task<OperationResultValue<Guid>> ExecuteAsync(CreateProjectUpdateCommand command, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ProjectUpdateCategory>(command.Category, ignoreCase: true, out var category))
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, ["Onbekende categorie."]);
        }

        if (!Enum.TryParse<ProjectUpdateVerificationStatus>(command.VerificationStatus, ignoreCase: true, out var verificationStatus))
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, ["Onbekende verificatiestatus."]);
        }

        if (string.IsNullOrWhiteSpace(command.Title))
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, ["Titel is verplicht."]);
        }

        var project = await projects.FindAsync(command.ProjectId, cancellationToken);
        if (project is null)
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.NotFound);
        }

        var now = timeProvider.GetUtcNow();
        var occurredAt = now;
        if (!string.IsNullOrWhiteSpace(command.OccurredAt))
        {
            if (!DateTimeOffset.TryParse(command.OccurredAt, out var parsed))
            {
                return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, ["Ongeldig tijdstip."]);
            }

            occurredAt = parsed;
        }

        ProjectUpdate? previous = null;
        if (command.SupersedesUpdateId is { } supersedesId)
        {
            previous = await projects.FindUpdateAsync(supersedesId, cancellationToken);
            if (previous is null || previous.ProjectId != command.ProjectId)
            {
                return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, ["De te corrigeren update bestaat niet."]);
            }
        }

        var update = ProjectUpdate.Create(
            command.ProjectId, category, command.Title, command.SummaryMarkdown, verificationStatus,
            command.ActorId, occurredAt, command.CommitSha, command.ReleaseTag, command.IssueIdentifier, command.Url,
            command.PageId, command.DecisionRecordId, command.MilestoneId, command.AttachmentReferenceId,
            command.SupersedesUpdateId, now);

        previous?.MarkSuperseded();
        projects.AddUpdate(update);

        outbox.Add(OutboxMessage.Create(
            "project-update.appended.v1", "project", command.ProjectId.ToString(),
            JsonSerializer.Serialize(new { projectId = command.ProjectId, updateId = update.Id, category = category.ToString() }),
            now));

        await projects.SaveChangesAsync(cancellationToken);

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User, command.ActorId, Source: "web", Action: "project.update_created",
                TargetType: "project", TargetId: project.Id.ToString(),
                Summary: $"Projectupdate '{update.Title}' toegevoegd.", command.CorrelationId, now),
            cancellationToken);

        return OperationResultValue.Success(update.Id);
    }
}

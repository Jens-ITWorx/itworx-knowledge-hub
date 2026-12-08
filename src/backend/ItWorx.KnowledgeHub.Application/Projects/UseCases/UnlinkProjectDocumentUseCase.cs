using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;

namespace ItWorx.KnowledgeHub.Application.Projects.UseCases;

public sealed record UnlinkProjectDocumentCommand(Guid DocumentId, Guid ActorId, string? CorrelationId);

/// <summary>Removes only the project/page relationship — the page itself is never
/// touched, let alone deleted (docs/15-project-hub.md: "Deletion cannot delete linked
/// pages").</summary>
public sealed class UnlinkProjectDocumentUseCase(IProjectRepository projects, IAuditEventRecorder auditEvents, TimeProvider timeProvider)
{
    public async Task<OperationResult> ExecuteAsync(UnlinkProjectDocumentCommand command, CancellationToken cancellationToken)
    {
        var document = await projects.FindDocumentAsync(command.DocumentId, cancellationToken);
        if (document is null)
        {
            return OperationResult.Failure(OperationStatus.NotFound);
        }

        projects.RemoveDocument(document);
        await projects.SaveChangesAsync(cancellationToken);

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User, command.ActorId, Source: "web", Action: "project.document_unlinked",
                TargetType: "project", TargetId: document.ProjectId.ToString(),
                Summary: "Documentkoppeling verwijderd.", command.CorrelationId, timeProvider.GetUtcNow()),
            cancellationToken);

        return OperationResult.Success();
    }
}

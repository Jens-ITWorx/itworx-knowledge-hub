using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Domain.Projects;

namespace ItWorx.KnowledgeHub.Application.Projects.UseCases;

public sealed record LinkProjectDocumentCommand(
    Guid ProjectId, Guid PageId, string Role, Guid ActorId, string? CorrelationId);

public sealed class LinkProjectDocumentUseCase(
    IProjectRepository projects,
    IPageRepository pages,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<OperationResultValue<Guid>> ExecuteAsync(LinkProjectDocumentCommand command, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ProjectDocumentRole>(command.Role, ignoreCase: true, out var role))
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, ["Onbekende documentrol."]);
        }

        var project = await projects.FindAsync(command.ProjectId, cancellationToken);
        if (project is null)
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.NotFound);
        }

        var page = await pages.FindAsync(command.PageId, cancellationToken);
        if (page is null)
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, ["Pagina bestaat niet."]);
        }

        if (await projects.DocumentLinkExistsAsync(command.ProjectId, command.PageId, role, cancellationToken))
        {
            return OperationResultValue.Failure<Guid>(
                OperationStatus.ValidationFailed, ["Deze pagina is al met deze rol aan het project gekoppeld."]);
        }

        var now = timeProvider.GetUtcNow();
        var document = ProjectDocument.Create(command.ProjectId, command.PageId, role, command.ActorId, now);
        projects.AddDocument(document);
        await projects.SaveChangesAsync(cancellationToken);

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User, command.ActorId, Source: "web", Action: "project.document_linked",
                TargetType: "project", TargetId: project.Id.ToString(),
                Summary: $"Pagina '{page.TitleValue}' gekoppeld als {role}.", command.CorrelationId, now),
            cancellationToken);

        return OperationResultValue.Success(document.Id);
    }
}

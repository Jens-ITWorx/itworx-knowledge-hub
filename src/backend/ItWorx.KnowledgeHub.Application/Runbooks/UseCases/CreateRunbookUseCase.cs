using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Application.Knowledge.UseCases;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Domain.Runbooks;

namespace ItWorx.KnowledgeHub.Application.Runbooks.UseCases;

public sealed record CreateRunbookCommand(
    Guid WorkspaceId,
    Guid? ParentPageId,
    string Title,
    string? Markdown,
    string? TemplateKey,
    string RiskLevel,
    bool RequiresMaintenanceWindow,
    int? EstimatedDurationMinutes,
    Guid ActorId,
    string? CorrelationId);

/// <summary>Creates a runbook as a <c>Page</c> (documentType <c>Runbook</c>) plus its
/// <see cref="RunbookProfile"/> validation/risk metadata — same sequential-commit,
/// best-effort-compensation pattern as <see cref="Decisions.UseCases.CreateDecisionUseCase"/>
/// (ADR-014).</summary>
public sealed class CreateRunbookUseCase(
    CreatePageUseCase createPage,
    IPageRepository pages,
    TrashPageUseCase trashPage,
    IRunbookRepository runbooks,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<OperationResultValue<Guid>> ExecuteAsync(CreateRunbookCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Title))
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, ["Titel is verplicht."]);
        }

        if (!Enum.TryParse<RunbookRiskLevel>(command.RiskLevel, ignoreCase: true, out var riskLevel))
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, ["Onbekend risiconiveau."]);
        }

        var pageResult = await createPage.ExecuteAsync(
            new CreatePageCommand(
                command.WorkspaceId, command.ParentPageId, command.Title, DocumentType.Runbook.ToString(),
                command.Markdown, command.TemplateKey, Tags: null, command.ActorId, command.CorrelationId),
            cancellationToken);

        if (pageResult.Status != PageOperationStatus.Success)
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, pageResult.Errors);
        }

        var now = timeProvider.GetUtcNow();

        try
        {
            var runbook = RunbookProfile.Create(
                pageResult.PageId!.Value, command.ActorId, riskLevel, command.RequiresMaintenanceWindow,
                command.EstimatedDurationMinutes, reviewDueAt: null, now);

            runbooks.Add(runbook);
            await runbooks.SaveChangesAsync(cancellationToken);

            await auditEvents.RecordAsync(
                new AuditEventRecord(
                    AuditActorKind.User, command.ActorId, Source: "web", Action: "runbook.created",
                    TargetType: "runbook", TargetId: runbook.Id.ToString(),
                    Summary: $"Runbook '{command.Title}' aangemaakt.", command.CorrelationId, now),
                cancellationToken);

            return OperationResultValue.Success(runbook.Id);
        }
        catch (Exception)
        {
            var page = await pages.FindAsync(pageResult.PageId!.Value, cancellationToken);
            var etag = await pages.GetETagAsync(pageResult.PageId!.Value, cancellationToken);
            if (page is not null && etag is not null)
            {
                await trashPage.ExecuteAsync(
                    new TrashPageCommand(pageResult.PageId!.Value, etag, command.ActorId, command.CorrelationId),
                    cancellationToken);
            }

            throw;
        }
    }
}

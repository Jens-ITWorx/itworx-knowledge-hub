using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Automation;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Application.Knowledge.UseCases;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Decisions;
using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Decisions.UseCases;

public sealed record CreateDecisionCommand(
    Guid WorkspaceId,
    Guid? ParentPageId,
    Guid? ProjectId,
    string Title,
    string? Markdown,
    string Summary,
    Guid? SupersedesDecisionId,
    Guid ActorId,
    string? CorrelationId);

/// <summary>
/// Creates an ADR as one transactional-in-intent step: a <c>Page</c> (documentType
/// <c>ArchitectureDecision</c>, so it gets the full Markdown editor, revisions and
/// search like any other page) plus its <see cref="DecisionRecord"/> lifecycle profile
/// (docs/16-runbooks-and-adrs.md — "unique page profile"). The two steps commit
/// sequentially rather than in one database transaction (ADR-014); if profile creation
/// fails after the page succeeded, the page is best-effort trashed so no orphaned,
/// profile-less ArchitectureDecision page is left visible.
/// </summary>
public sealed class CreateDecisionUseCase(
    CreatePageUseCase createPage,
    IPageRepository pages,
    TrashPageUseCase trashPage,
    IDecisionRepository decisions,
    IAuditEventRecorder auditEvents,
    IOutboxRepository outbox,
    TimeProvider timeProvider)
{
    public async Task<OperationResultValue<Guid>> ExecuteAsync(CreateDecisionCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Title))
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, ["Titel is verplicht."]);
        }

        DecisionRecord? supersedes = null;
        if (command.SupersedesDecisionId is { } supersedesId)
        {
            supersedes = await decisions.FindAsync(supersedesId, cancellationToken);
            if (supersedes is null)
            {
                return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, ["De te vervangen beslissing bestaat niet."]);
            }
        }

        var pageResult = await createPage.ExecuteAsync(
            new CreatePageCommand(
                command.WorkspaceId, command.ParentPageId, command.Title, DocumentType.ArchitectureDecision.ToString(),
                command.Markdown, TemplateKey: null, Tags: null, command.ActorId, command.CorrelationId),
            cancellationToken);

        if (pageResult.Status != PageOperationStatus.Success)
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, pageResult.Errors);
        }

        var now = timeProvider.GetUtcNow();

        try
        {
            var number = await decisions.GetNextDecisionNumberAsync(command.WorkspaceId, command.ProjectId, cancellationToken);
            var decision = DecisionRecord.Create(
                command.WorkspaceId, command.ProjectId, pageResult.PageId!.Value, number,
                DateOnly.FromDateTime(now.UtcDateTime), command.Summary, command.SupersedesDecisionId,
                command.ActorId, now);

            decisions.Add(decision);

            outbox.Add(OutboxMessage.Create(
                "decision.created.v1", "decision", decision.Id.ToString(),
                JsonSerializer.Serialize(new { decisionId = decision.Id, pageId = decision.PageId, decisionNumber = number }),
                now));

            await decisions.SaveChangesAsync(cancellationToken);

            await auditEvents.RecordAsync(
                new AuditEventRecord(
                    AuditActorKind.User, command.ActorId, Source: "web", Action: "decision.created",
                    TargetType: "decision", TargetId: decision.Id.ToString(),
                    Summary: $"ADR-{number} '{command.Title}' aangemaakt.", command.CorrelationId, now),
                cancellationToken);

            return OperationResultValue.Success(decision.Id);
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

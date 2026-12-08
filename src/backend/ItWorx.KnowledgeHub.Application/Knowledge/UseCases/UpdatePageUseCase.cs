using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Automation;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record UpdatePageCommand(
    Guid PageId,
    string Title,
    string Markdown,
    string DocumentType,
    string DocumentStatus,
    string? ChangeSummary,
    IReadOnlyList<string>? Tags,
    string ExpectedETag,
    Guid ActorId,
    string? CorrelationId);

public sealed class UpdatePageUseCase(
    IPageRepository pages,
    LinkResolutionService linkResolution,
    IAuditEventRecorder auditEvents,
    IOutboxRepository outbox,
    TimeProvider timeProvider)
{
    public async Task<PageOperationResult> ExecuteAsync(UpdatePageCommand command, CancellationToken cancellationToken)
    {
        PageTitle title;
        try
        {
            title = PageTitle.Create(command.Title);
        }
        catch (ArgumentException ex)
        {
            return PageOperationResult.Failure(PageOperationStatus.ValidationFailed, [ex.Message]);
        }

        if (!Enum.TryParse<DocumentType>(command.DocumentType, ignoreCase: true, out var documentType))
        {
            return PageOperationResult.Failure(PageOperationStatus.ValidationFailed, ["Onbekend documenttype."]);
        }

        if (!Enum.TryParse<DocumentStatus>(command.DocumentStatus, ignoreCase: true, out var documentStatus))
        {
            return PageOperationResult.Failure(PageOperationStatus.ValidationFailed, ["Onbekende status."]);
        }

        var page = await pages.FindForUpdateAsync(command.PageId, command.ExpectedETag, cancellationToken);
        if (page is null)
        {
            return PageOperationResult.Failure(PageOperationStatus.NotFound);
        }

        if (page.IsTrashed)
        {
            return PageOperationResult.Failure(PageOperationStatus.Trashed);
        }

        var now = timeProvider.GetUtcNow();

        try
        {
            page.Publish(title, command.Markdown, documentType, documentStatus, command.ActorId, now);
        }
        catch (InvalidOperationException ex)
        {
            return PageOperationResult.Failure(PageOperationStatus.Trashed, [ex.Message]);
        }

        if (command.Tags is not null)
        {
            page.ReplaceTags(command.Tags);
        }

        var resolution = await linkResolution.ResolveAsync(
            page.WorkspaceId, page.Id, page.CurrentRevisionNumber, command.Markdown, cancellationToken);

        pages.ReplaceLinks(page.Id, resolution.Links);
        pages.AddRevision(PageRevision.FromPage(page, command.ChangeSummary));

        outbox.Add(OutboxMessage.Create(
            "page.updated.v1", "page", page.Id.ToString(),
            JsonSerializer.Serialize(new { pageId = page.Id, revisionNumber = page.CurrentRevisionNumber }),
            now));

        try
        {
            await pages.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return PageOperationResult.Failure(PageOperationStatus.ConcurrencyConflict);
        }

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                command.ActorId,
                Source: "web",
                Action: "page.published",
                TargetType: "page",
                TargetId: page.Id.ToString(),
                Summary: $"Pagina '{title.Value}' bijgewerkt (revisie {page.CurrentRevisionNumber}).",
                command.CorrelationId,
                now),
            cancellationToken);

        var etag = await pages.GetETagAsync(page.Id, cancellationToken);
        return PageOperationResult.Success(etag!);
    }
}

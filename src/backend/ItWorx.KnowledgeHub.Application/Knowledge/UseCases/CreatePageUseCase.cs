using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Automation;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record CreatePageCommand(
    Guid WorkspaceId,
    Guid? ParentPageId,
    string Title,
    string? DocumentType,
    string? Markdown,
    string? TemplateKey,
    IReadOnlyList<string>? Tags,
    Guid ActorId,
    string? CorrelationId);

public sealed record CreatePageResult(PageOperationStatus Status, Guid? PageId, string? ETag, IReadOnlyList<string> Errors)
{
    public static CreatePageResult Success(Guid pageId, string etag) =>
        new(PageOperationStatus.Success, pageId, etag, []);

    public static CreatePageResult Failure(PageOperationStatus status, IReadOnlyList<string>? errors = null) =>
        new(status, null, null, errors ?? []);
}

public sealed class CreatePageUseCase(
    IPageRepository pages,
    ITemplateProvider templates,
    LinkResolutionService linkResolution,
    IAuditEventRecorder auditEvents,
    IOutboxRepository outbox,
    TimeProvider timeProvider)
{
    public async Task<CreatePageResult> ExecuteAsync(CreatePageCommand command, CancellationToken cancellationToken)
    {
        PageTitle title;
        try
        {
            title = PageTitle.Create(command.Title);
        }
        catch (ArgumentException ex)
        {
            return CreatePageResult.Failure(PageOperationStatus.ValidationFailed, [ex.Message]);
        }

        var markdown = command.Markdown ?? string.Empty;
        var documentType = DocumentType.WikiPage;

        if (!string.IsNullOrWhiteSpace(command.TemplateKey))
        {
            var template = templates.FindTemplate(command.TemplateKey);
            if (template is null)
            {
                return CreatePageResult.Failure(
                    PageOperationStatus.ValidationFailed,
                    [$"Onbekende sjabloon '{command.TemplateKey}'."]);
            }

            markdown = template.MarkdownBody.Replace("{{title}}", title.Value, StringComparison.Ordinal);
            documentType = template.DocumentType;
        }
        else if (!string.IsNullOrWhiteSpace(command.DocumentType)
            && Enum.TryParse<DocumentType>(command.DocumentType, ignoreCase: true, out var parsed))
        {
            documentType = parsed;
        }

        if (command.ParentPageId is { } parentId && await pages.FindAsync(parentId, cancellationToken) is null)
        {
            return CreatePageResult.Failure(
                PageOperationStatus.ValidationFailed,
                ["Bovenliggende pagina bestaat niet."]);
        }

        var siblings = await pages.GetSiblingsAsync(
            command.WorkspaceId, command.ParentPageId, includeTrashed: false, cancellationToken);
        var sortKey = siblings.Count == 0
            ? SortKey.First()
            : SortKey.Next(siblings[^1].SortKey);

        var now = timeProvider.GetUtcNow();
        var page = Page.Create(
            command.WorkspaceId,
            command.ParentPageId,
            sortKey,
            title,
            documentType,
            markdown,
            command.ActorId,
            now);

        if (command.Tags is { Count: > 0 })
        {
            page.ReplaceTags(command.Tags);
        }

        var resolution = await linkResolution.ResolveAsync(
            command.WorkspaceId, page.Id, page.CurrentRevisionNumber, markdown, cancellationToken);

        pages.Add(page);
        pages.ReplaceLinks(page.Id, resolution.Links);
        pages.AddRevision(PageRevision.FromPage(page, changeSummary: "Pagina aangemaakt."));

        // Staged on the same unit of work as the page insert above, so the following
        // single SaveChangesAsync call commits both atomically (docs/24-mcp-readiness.md
        // "Outbox events", M6-A06 "audit and outbox records in the same transaction").
        outbox.Add(OutboxMessage.Create(
            "page.created.v1", "page", page.Id.ToString(),
            JsonSerializer.Serialize(new { pageId = page.Id, title = title.Value, documentType = documentType.ToString() }),
            now));

        await pages.SaveChangesAsync(cancellationToken);

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                command.ActorId,
                Source: "web",
                Action: "page.created",
                TargetType: "page",
                TargetId: page.Id.ToString(),
                Summary: $"Pagina '{title.Value}' aangemaakt.",
                command.CorrelationId,
                now),
            cancellationToken);

        var etag = await pages.GetETagAsync(page.Id, cancellationToken);
        return CreatePageResult.Success(page.Id, etag!);
    }
}

namespace ItWorx.KnowledgeHub.Domain.Knowledge;

/// <summary>
/// An immutable snapshot of semantically relevant page state, created every time a page
/// is published. Never updated or deleted through ordinary application flows
/// (docs/07-domain-model.md).
/// </summary>
public sealed class PageRevision
{
    private PageRevision(
        Guid id,
        Guid pageId,
        long revisionNumber,
        string title,
        string slug,
        string markdown,
        Guid? parentPageId,
        string sortKey,
        DocumentType documentType,
        DocumentStatus documentStatus,
        string contentHash,
        Guid? authoredBy,
        string? changeSummary,
        DateTimeOffset createdAt)
    {
        Id = id;
        PageId = pageId;
        RevisionNumber = revisionNumber;
        Title = title;
        Slug = slug;
        Markdown = markdown;
        ParentPageId = parentPageId;
        SortKey = sortKey;
        DocumentType = documentType;
        DocumentStatus = documentStatus;
        ContentHash = contentHash;
        AuthoredBy = authoredBy;
        ChangeSummary = changeSummary;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid PageId { get; private set; }

    public long RevisionNumber { get; private set; }

    public string Title { get; private set; }

    public string Slug { get; private set; }

    public string Markdown { get; private set; }

    public Guid? ParentPageId { get; private set; }

    public string SortKey { get; private set; }

    public DocumentType DocumentType { get; private set; }

    public DocumentStatus DocumentStatus { get; private set; }

    public string ContentHash { get; private set; }

    public Guid? AuthoredBy { get; private set; }

    public string? ChangeSummary { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static PageRevision FromPage(Page page, string? changeSummary) => new(
        Guid.NewGuid(),
        page.Id,
        page.CurrentRevisionNumber,
        page.TitleValue,
        page.SlugValue,
        page.Markdown,
        page.ParentPageId,
        page.SortKeyValue,
        page.DocumentType,
        page.DocumentStatus,
        page.ContentHash,
        page.UpdatedBy,
        changeSummary,
        page.UpdatedAt);
}

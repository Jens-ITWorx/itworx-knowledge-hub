namespace ItWorx.KnowledgeHub.Contracts.Knowledge;

public sealed record PageDetail(
    Guid Id,
    Guid WorkspaceId,
    Guid? ParentPageId,
    string Title,
    string Slug,
    string Markdown,
    string RenderedHtml,
    string DocumentType,
    string DocumentStatus,
    long CurrentRevisionNumber,
    IReadOnlyList<string> Tags,
    IReadOnlyList<BreadcrumbEntry> Breadcrumb,
    Guid? CreatedBy,
    Guid? UpdatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? TrashedAt,
    string ETag);

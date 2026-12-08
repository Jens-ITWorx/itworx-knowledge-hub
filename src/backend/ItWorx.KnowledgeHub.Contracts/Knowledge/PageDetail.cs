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
    string ETag,
    PageReviewInfo? Review = null,
    PageOriginInfo? Origin = null);

/// <summary>Where a mirrored page comes from (M13, ADR-045). Title and the managed part
/// are read-only in the knowledge base; <see cref="State"/> is <c>Synced</c>,
/// <c>Conflict</c> or <c>AcceptSource</c>.</summary>
public sealed record PageOriginInfo(
    string Kind,
    string Repository,
    string Path,
    string CommitSha,
    string State,
    string? WebUrl);

/// <summary>Content review metadata (M10 L08). <see cref="IsCurrent"/> is false once a
/// newer revision has been published after the review.</summary>
public sealed record PageReviewInfo(
    Guid ReviewedBy,
    string? ReviewedByName,
    DateTimeOffset ReviewedAt,
    long ReviewedRevisionNumber,
    bool IsCurrent);

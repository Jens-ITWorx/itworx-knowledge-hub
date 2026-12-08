namespace ItWorx.KnowledgeHub.Contracts.Runbooks;

public sealed record CreateRunbookRequest(
    Guid? ParentPageId, string Title, string? Markdown, string? TemplateKey, string RiskLevel,
    bool RequiresMaintenanceWindow, int? EstimatedDurationMinutes);

public sealed record UpdateRunbookProfileRequest(
    Guid Owner, string RiskLevel, string Status, bool RequiresMaintenanceWindow, int? EstimatedDurationMinutes, string? ReviewDueAt);

public sealed record RunbookDetail(
    Guid Id,
    Guid PageId,
    Guid Owner,
    string RiskLevel,
    string Status,
    bool RequiresMaintenanceWindow,
    int? EstimatedDurationMinutes,
    string? ReviewDueAt,
    DateTimeOffset? LastValidatedAt,
    Guid? ValidatedBy,
    bool IsStale,
    string Title,
    string Markdown,
    string RenderedHtml,
    long CurrentRevisionNumber,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string ETag);

public sealed record RunbookSummary(
    Guid Id,
    Guid PageId,
    string Title,
    string RiskLevel,
    string Status,
    bool IsStale,
    DateTimeOffset? LastValidatedAt,
    DateTimeOffset UpdatedAt);

public sealed record RunbookListResponse(IReadOnlyList<RunbookSummary> Items, string? NextCursor);

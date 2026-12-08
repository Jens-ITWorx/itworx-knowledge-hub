namespace ItWorx.KnowledgeHub.Contracts.Decisions;

public sealed record CreateDecisionRequest(
    Guid? ParentPageId, Guid? ProjectId, string Title, string? Markdown, string Summary, Guid? SupersedesDecisionId);

public sealed record DecisionLineageEntry(Guid Id, int DecisionNumber, string Status, string Summary);

public sealed record DecisionDetail(
    Guid Id,
    Guid WorkspaceId,
    Guid? ProjectId,
    Guid PageId,
    int DecisionNumber,
    string Status,
    string DecisionDate,
    string Title,
    string Markdown,
    string RenderedHtml,
    string Summary,
    DecisionLineageEntry? Supersedes,
    DecisionLineageEntry? SupersededBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string ETag);

public sealed record DecisionSummary(
    Guid Id, Guid? ProjectId, int DecisionNumber, string Status, string Title, string DecisionDate, string Summary, DateTimeOffset UpdatedAt);

public sealed record DecisionListResponse(IReadOnlyList<DecisionSummary> Items, string? NextCursor);

namespace ItWorx.KnowledgeHub.Contracts.Knowledge;

public sealed record PageRevisionDetailResponse(
    long RevisionNumber,
    string Title,
    string Markdown,
    string RenderedHtml,
    string DocumentType,
    string DocumentStatus,
    Guid? AuthoredBy,
    string? ChangeSummary,
    DateTimeOffset CreatedAt);

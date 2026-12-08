namespace ItWorx.KnowledgeHub.Contracts.Knowledge;

public sealed record PageRevisionSummary(
    long RevisionNumber,
    string Title,
    string DocumentType,
    string DocumentStatus,
    Guid? AuthoredBy,
    string? ChangeSummary,
    DateTimeOffset CreatedAt);

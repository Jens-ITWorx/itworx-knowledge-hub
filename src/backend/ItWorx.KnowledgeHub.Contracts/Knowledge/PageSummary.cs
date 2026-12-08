namespace ItWorx.KnowledgeHub.Contracts.Knowledge;

public sealed record PageSummary(
    Guid Id,
    Guid? ParentPageId,
    string Title,
    string Slug,
    string DocumentType,
    string DocumentStatus,
    bool HasChildren,
    DateTimeOffset UpdatedAt);

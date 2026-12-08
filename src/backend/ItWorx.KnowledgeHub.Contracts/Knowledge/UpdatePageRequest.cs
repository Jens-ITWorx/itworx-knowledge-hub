namespace ItWorx.KnowledgeHub.Contracts.Knowledge;

public sealed record UpdatePageRequest(
    string Title,
    string Markdown,
    string DocumentType,
    string DocumentStatus,
    string? ChangeSummary,
    IReadOnlyList<string>? Tags = null);

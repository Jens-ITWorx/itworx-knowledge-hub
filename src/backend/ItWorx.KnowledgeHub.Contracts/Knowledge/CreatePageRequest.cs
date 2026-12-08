namespace ItWorx.KnowledgeHub.Contracts.Knowledge;

public sealed record CreatePageRequest(
    Guid? ParentPageId,
    string Title,
    string? DocumentType,
    string? Markdown,
    string? TemplateKey,
    IReadOnlyList<string>? Tags = null);

namespace ItWorx.KnowledgeHub.Contracts.Knowledge;

public sealed record DraftResponse(
    string DraftKey,
    Guid? PageId,
    long? BaseRevisionNumber,
    string Title,
    string Markdown,
    DateTimeOffset UpdatedAt,
    DateTimeOffset ExpiresAt,
    bool BaseRevisionIsStale = false,
    IReadOnlyList<string>? Tags = null,
    string? DocumentType = null,
    string? DocumentStatus = null,
    string? ChangeSummary = null);

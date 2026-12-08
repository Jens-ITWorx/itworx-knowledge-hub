namespace ItWorx.KnowledgeHub.Contracts.Knowledge;

/// <summary>
/// One entry in the RAG publication manifest (docs/32-rag-publication-convention.md).
/// <see cref="Markdown"/> and <see cref="Checksum"/> are always <c>null</c> when
/// <see cref="Retired"/> is <c>true</c> — an ingestion/sync client must never treat a
/// retired entry's absent fields as "unchanged," only as "withdraw this content."
/// </summary>
public sealed record RagPublicationManifestItem(
    Guid ContentId,
    string DocumentType,
    string DocumentStatus,
    string Title,
    string Slug,
    string CanonicalUrl,
    string? Markdown,
    long Revision,
    string? Checksum,
    string Locale,
    string? Space,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? PublishedAt,
    bool Retired,
    string? RetiredReason);

public sealed record RagPublicationManifestResponse(IReadOnlyList<RagPublicationManifestItem> Items, string? NextCursor);

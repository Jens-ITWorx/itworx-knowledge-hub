namespace ItWorx.KnowledgeHub.Application.Knowledge;

public sealed record SearchHit(
    Guid Id,
    Guid? ParentPageId,
    string Title,
    string Slug,
    string DocumentType,
    string DocumentStatus,
    IReadOnlyList<string> Tags,
    DateTimeOffset UpdatedAt,
    string Snippet,
    double Rank);

public sealed record SearchPage(IReadOnlyList<SearchHit> Items, string? NextCursor);

/// <summary>
/// Application-facing port over PostgreSQL full-text + trigram search
/// (docs/10-search-and-indexing.md). Implemented with raw parameterized SQL rather than
/// LINQ: the weighted <c>tsvector</c> ranking, <c>ts_headline</c> snippet generation and
/// trigram similarity fallback for typo-tolerant title matching have no reliable,
/// version-verified EF Core LINQ translation in this project's stack, so — following the
/// same caution applied to the abandoned custom Markdig parser in M2 (ADR-011) — this
/// port is implemented against directly-testable raw SQL instead of an unverified
/// LINQ-to-SQL translation path.
/// </summary>
public interface ISearchRepository
{
    Task<SearchPage> SearchAsync(
        Guid workspaceId,
        string query,
        string? tag,
        string? documentType,
        string? cursor,
        int limit,
        CancellationToken cancellationToken);
}

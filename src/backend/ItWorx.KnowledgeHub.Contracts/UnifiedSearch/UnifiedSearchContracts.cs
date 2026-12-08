namespace ItWorx.KnowledgeHub.Contracts.UnifiedSearch;

/// <summary>One permission-filtered, cursor-paginated page across the workspace search corpus.</summary>
public sealed record UnifiedSearchResponse(
    IReadOnlyList<UnifiedSearchResultItem> Items,
    UnifiedSearchCounts Counts,
    string? NextCursor);

/// <summary>Counts over the complete matching visible population, before pagination.</summary>
public sealed record UnifiedSearchCounts(
    int Knowledge,
    int Projects,
    int Services,
    int Runbooks,
    int Decisions)
{
    public int Total => Knowledge + Projects + Services + Runbooks + Decisions;
}

/// <param name="Path">Knowledge results only: titles of the readable ancestors from the
/// root down to the parent, so equally named documents can be told apart. Null for
/// other kinds.</param>
/// <param name="PathTruncated">True when the path stops before the root, because an
/// ancestor is not readable (trashed or another workspace) or the depth bound was
/// reached.</param>
public sealed record UnifiedSearchResultItem(
    string Kind,
    Guid Id,
    string Title,
    string Summary,
    string Snippet,
    DateTimeOffset UpdatedAt,
    string Href,
    IReadOnlyList<string>? Path = null,
    bool PathTruncated = false);

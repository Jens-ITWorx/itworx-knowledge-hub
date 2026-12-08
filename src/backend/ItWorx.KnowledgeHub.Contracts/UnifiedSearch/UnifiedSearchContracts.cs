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

public sealed record UnifiedSearchResultItem(
    string Kind,
    Guid Id,
    string Title,
    string Summary,
    string Snippet,
    DateTimeOffset UpdatedAt,
    string Href);

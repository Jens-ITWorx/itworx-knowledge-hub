namespace ItWorx.KnowledgeHub.Application.UnifiedSearch;

public enum UnifiedSearchKind
{
    Knowledge,
    Projects,
    Services,
    Runbooks,
    Decisions
}

public sealed record UnifiedSearchHit(
    string Kind,
    Guid Id,
    string Title,
    string Summary,
    string Snippet,
    DateTimeOffset UpdatedAt,
    string Href,
    double Rank,
    IReadOnlyList<string>? Path = null,
    bool PathTruncated = false);

public sealed record UnifiedSearchCountsResult(
    int Knowledge,
    int Projects,
    int Services,
    int Runbooks,
    int Decisions);

public sealed record UnifiedSearchPage(
    IReadOnlyList<UnifiedSearchHit> Items,
    UnifiedSearchCountsResult Counts,
    string? NextCursor);

/// <summary>Workspace-scoped search port. Implementations must apply visibility and trash
/// predicates before producing counts, snippets, or paginated results.</summary>
public interface IUnifiedSearchRepository
{
    Task<UnifiedSearchPage> SearchAsync(
        Guid workspaceId,
        string query,
        string? tag,
        UnifiedSearchKind? kind,
        string? cursor,
        int limit,
        CancellationToken cancellationToken);
}

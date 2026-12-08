namespace ItWorx.KnowledgeHub.Application.UnifiedSearch;

public sealed class UnifiedSearchUseCase(IUnifiedSearchRepository repository)
{
    public Task<UnifiedSearchPage> ExecuteAsync(
        Guid workspaceId,
        string? query,
        string? tag,
        UnifiedSearchKind? kind,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var normalizedQuery = (query ?? string.Empty).Trim();
        if (normalizedQuery.Length > 500)
        {
            normalizedQuery = normalizedQuery[..500];
        }

        var normalizedTag = string.IsNullOrWhiteSpace(tag) ? null : tag.Trim().ToLowerInvariant();

        // An empty query is useful for tag-only browsing, but never means an
        // unfiltered workspace scan.
        if (normalizedQuery.Length == 0 && normalizedTag is null)
        {
            return Task.FromResult(new UnifiedSearchPage(
                [], new UnifiedSearchCountsResult(0, 0, 0, 0, 0), null));
        }

        return repository.SearchAsync(workspaceId, normalizedQuery, normalizedTag, kind, cursor, limit, cancellationToken);
    }
}

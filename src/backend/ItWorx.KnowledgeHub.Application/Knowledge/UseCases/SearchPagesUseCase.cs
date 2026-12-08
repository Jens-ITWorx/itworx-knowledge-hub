using ItWorx.KnowledgeHub.Application.Operations;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record SearchPagesQuery(
    Guid WorkspaceId,
    string Query,
    string? Tag,
    string? DocumentType,
    string? Cursor,
    int Limit);

/// <summary>
/// Search authorization is entirely SQL-level (docs/10-search-and-indexing.md —
/// "not acceptable to retrieve top global results and filter in application memory"):
/// <see cref="ISearchRepository"/> always scopes to one workspace and always excludes
/// trashed pages. This product's current authorization model (docs/07-domain-model.md)
/// is workspace-role-based only — there is no finer per-page ACL yet — so "no leak"
/// here means "never trashed content, never another workspace's content, never
/// reachable by an unauthenticated caller" (the endpoint itself requires Reader),
/// not per-page grants that do not exist in this product yet.
/// </summary>
public sealed class SearchPagesUseCase(ISearchRepository search, PlatformMetrics? metrics = null)
{
    public async Task<SearchPage> ExecuteAsync(SearchPagesQuery query, CancellationToken cancellationToken)
    {
        using var measurement = metrics?.Start("search");
        var result = await search.SearchAsync(query.WorkspaceId, query.Query, query.Tag, query.DocumentType, query.Cursor, query.Limit, cancellationToken);
        measurement?.Complete(result.Items.Count);
        return result;
    }
}

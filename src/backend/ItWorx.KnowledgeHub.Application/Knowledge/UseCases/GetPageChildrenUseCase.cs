using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record PageChildSummary(Page Page, bool HasChildren);

public sealed record PageChildrenResult(IReadOnlyList<PageChildSummary> Items, string? NextCursor);

/// <summary>Lazily loads one bounded page of children at a time — never the whole tree
/// — so navigation stays fast even at very large scale
/// (docs/27-acceptance-matrix.md, M2-A07).</summary>
public sealed class GetPageChildrenUseCase(IPageRepository pages)
{
    public async Task<PageChildrenResult> ExecuteAsync(
        Guid workspaceId,
        Guid? parentPageId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var page = await pages.GetChildrenAsync(
            workspaceId, parentPageId, includeTrashed: false, cursor, limit, cancellationToken);

        var items = new List<PageChildSummary>(page.Items.Count);
        foreach (var child in page.Items)
        {
            items.Add(new PageChildSummary(child, await pages.HasChildrenAsync(child.Id, cancellationToken)));
        }

        return new PageChildrenResult(items, page.NextCursor);
    }
}

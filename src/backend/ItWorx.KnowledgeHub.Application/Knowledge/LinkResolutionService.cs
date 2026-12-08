using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge;

public sealed record LinkResolutionResult(
    IReadOnlyList<PageLink> Links,
    IReadOnlyDictionary<string, ResolvedLinkTarget> ResolvedTargets);

/// <summary>
/// Resolves every <c>[[..]]</c> internal link authored in a page's Markdown against the
/// workspace's current pages, at publish time (docs/11-markdown-and-linking.md).
/// Shared by every use case that publishes page content, so resolution behavior stays
/// identical for creation and later edits.
/// </summary>
public sealed class LinkResolutionService(IPageRepository pages)
{
    public async Task<LinkResolutionResult> ResolveAsync(
        Guid workspaceId,
        Guid sourcePageId,
        long sourceRevisionNumber,
        string markdown,
        CancellationToken cancellationToken)
    {
        var extracted = InternalLinkExtractor.Extract(markdown);
        var links = new List<PageLink>(extracted.Count);
        var resolvedTargets = new Dictionary<string, ResolvedLinkTarget>(StringComparer.Ordinal);

        // Resolve each distinct target once even if authored multiple times.
        var cache = new Dictionary<string, IReadOnlyList<Page>>(StringComparer.Ordinal);

        foreach (var link in extracted)
        {
            var normalized = InternalLinkExtractor.NormalizeTitle(link.TargetText);

            if (!cache.TryGetValue(normalized, out var matches))
            {
                matches = await pages.FindAllByNormalizedTitleAsync(workspaceId, normalized, cancellationToken);
                cache[normalized] = matches;
            }

            var (targetPageId, state) = matches.Count switch
            {
                0 => ((Guid?)null, PageLinkResolutionState.Unresolved),
                1 => (matches[0].Id, PageLinkResolutionState.Resolved),
                _ => (null, PageLinkResolutionState.Ambiguous)
            };

            links.Add(PageLink.Create(
                sourcePageId,
                sourceRevisionNumber,
                link.OccurrenceIndex,
                link.TargetText,
                link.DisplayLabel,
                targetPageId,
                state));

            if (state == PageLinkResolutionState.Resolved && !resolvedTargets.ContainsKey(normalized))
            {
                resolvedTargets[normalized] = new ResolvedLinkTarget(matches[0].Id, matches[0].SlugValue);
            }
        }

        return new LinkResolutionResult(links, resolvedTargets);
    }
}

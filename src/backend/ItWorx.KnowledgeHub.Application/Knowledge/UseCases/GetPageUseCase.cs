using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record PageDetailResult(
    Page Page,
    string RenderedHtml,
    IReadOnlyList<Page> Breadcrumb,
    string ETag,
    string? ReviewerDisplayName = null,
    ItWorx.KnowledgeHub.Application.Sources.GitPageOrigin? Origin = null,
    string? OriginWebUrl = null);

public sealed class GetPageUseCase(
    IPageRepository pages,
    IMarkdownRenderer renderer,
    IUserAccountManager userAccounts,
    ItWorx.KnowledgeHub.Application.Sources.IGitDocumentSourceRepository? gitSources = null,
    ItWorx.KnowledgeHub.Application.Sources.IGitRepositoryReader? gitReader = null)
{
    public async Task<PageDetailResult?> ExecuteAsync(Guid pageId, CancellationToken cancellationToken)
    {
        var page = await pages.FindAsync(pageId, cancellationToken);
        if (page is null)
        {
            return null;
        }

        var breadcrumb = await pages.GetBreadcrumbAsync(pageId, cancellationToken);
        var resolvedLinks = await BuildResolvedLinksAsync(page, cancellationToken);
        var html = renderer.RenderToSafeHtml(page.Markdown, resolvedLinks);
        var etag = await pages.GetETagAsync(pageId, cancellationToken) ?? string.Empty;

        // Only the reviewer's display name is exposed, never their e-mail address.
        var reviewerName = page.ReviewedBy is { } reviewerId
            ? (await userAccounts.FindByIdAsync(reviewerId, cancellationToken))?.DisplayName
            : null;

        var origin = gitSources is null ? null : await gitSources.FindOriginAsync(page.Id, cancellationToken);
        var originUrl = origin is null ? null : gitReader?.FileWebUrl(origin.Repository, origin.CommitSha, origin.Path);
        return new PageDetailResult(page, html, breadcrumb, etag, reviewerName, origin, originUrl);
    }

    /// <summary>
    /// Builds the render-time link lookup from this page's *persisted* links (resolved
    /// the last time it was published), following each resolved target's *current*
    /// slug for a nicer URL. This deliberately does not re-resolve by text: once a
    /// link resolves to a stable page ID, it must keep pointing at that page even if
    /// the target's title later changes (docs/11-markdown-and-linking.md).
    /// </summary>
    private async Task<Dictionary<string, ResolvedLinkTarget>> BuildResolvedLinksAsync(
        Page page,
        CancellationToken cancellationToken)
    {
        var links = await pages.GetLinksForPageAsync(page.Id, cancellationToken);
        var resolved = new Dictionary<string, ResolvedLinkTarget>(StringComparer.Ordinal);

        foreach (var link in links)
        {
            if (link.ResolutionState != PageLinkResolutionState.Resolved || link.TargetPageId is not { } targetId)
            {
                continue;
            }

            var normalized = InternalLinkExtractor.NormalizeTitle(link.TargetText);
            if (resolved.ContainsKey(normalized))
            {
                continue;
            }

            var targetPage = await pages.FindAsync(targetId, cancellationToken);
            if (targetPage is not null)
            {
                resolved[normalized] = new ResolvedLinkTarget(targetPage.Id, targetPage.SlugValue);
            }
        }

        return resolved;
    }
}

using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record PageRevisionDetailResult(PageRevision Revision, string RenderedHtml);

public sealed class GetPageRevisionUseCase(IPageRepository pages, IMarkdownRenderer renderer)
{
    public async Task<PageRevisionDetailResult?> ExecuteAsync(Guid pageId, long revisionNumber, CancellationToken cancellationToken)
    {
        var revision = await pages.GetRevisionAsync(pageId, revisionNumber, cancellationToken);
        if (revision is null)
        {
            return null;
        }

        // A historical revision's Markdown is rendered without re-resolving internal
        // links against the page's *current* persisted link table (which reflects only
        // the latest publish) — showing plain rendered content for a past snapshot is
        // preferable to showing links that silently point at today's targets.
        var html = renderer.RenderToSafeHtml(revision.Markdown, new Dictionary<string, ResolvedLinkTarget>(StringComparer.Ordinal));
        return new PageRevisionDetailResult(revision, html);
    }
}

using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed class GetPageBacklinksUseCase(IPageRepository pages)
{
    public async Task<IReadOnlyList<Page>?> ExecuteAsync(Guid pageId, CancellationToken cancellationToken)
    {
        var page = await pages.FindAsync(pageId, cancellationToken);
        if (page is null)
        {
            return null;
        }

        return await pages.GetBacklinkSourcesAsync(pageId, cancellationToken);
    }
}

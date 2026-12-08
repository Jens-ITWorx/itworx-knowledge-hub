using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed class GetPageRevisionsUseCase(IPageRepository pages)
{
    public async Task<IReadOnlyList<PageRevision>?> ExecuteAsync(Guid pageId, CancellationToken cancellationToken)
    {
        var page = await pages.FindAsync(pageId, cancellationToken);
        if (page is null)
        {
            return null;
        }

        return await pages.GetRevisionsAsync(pageId, cancellationToken);
    }
}

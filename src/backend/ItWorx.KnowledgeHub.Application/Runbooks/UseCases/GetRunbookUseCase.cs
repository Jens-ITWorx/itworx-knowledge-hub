using ItWorx.KnowledgeHub.Application.Knowledge.UseCases;
using ItWorx.KnowledgeHub.Domain.Runbooks;

namespace ItWorx.KnowledgeHub.Application.Runbooks.UseCases;

public sealed record RunbookDetailResult(RunbookProfile Runbook, PageDetailResult Page, string ETag, bool IsStale);

public sealed class GetRunbookUseCase(IRunbookRepository runbooks, GetPageUseCase getPage)
{
    public async Task<RunbookDetailResult?> ExecuteAsync(Guid runbookId, CancellationToken cancellationToken)
    {
        var runbook = await runbooks.FindAsync(runbookId, cancellationToken);
        if (runbook is null)
        {
            return null;
        }

        var page = await getPage.ExecuteAsync(runbook.PageId, cancellationToken);
        if (page is null)
        {
            return null;
        }

        var etag = await runbooks.GetETagAsync(runbookId, cancellationToken) ?? string.Empty;
        return new RunbookDetailResult(runbook, page, etag, runbook.IsStaleAgainst(page.Page.CurrentRevisionNumber));
    }
}

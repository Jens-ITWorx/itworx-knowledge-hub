namespace ItWorx.KnowledgeHub.Application.Runbooks.UseCases;

public sealed class ListRunbooksUseCase(IRunbookRepository runbooks)
{
    public Task<RunbookListPage> ExecuteAsync(
        Guid workspaceId, string? riskLevel, string? status, string? cursor, int limit, CancellationToken cancellationToken) =>
        runbooks.ListAsync(workspaceId, riskLevel, status, cursor, limit, cancellationToken);
}

namespace ItWorx.KnowledgeHub.Application.Decisions.UseCases;

public sealed class ListDecisionsUseCase(IDecisionRepository decisions)
{
    public Task<DecisionListPage> ExecuteAsync(
        Guid workspaceId, Guid? projectId, string? status, string? cursor, int limit, CancellationToken cancellationToken) =>
        decisions.ListAsync(workspaceId, projectId, status, cursor, limit, cancellationToken);
}

namespace ItWorx.KnowledgeHub.Application.Projects.UseCases;

public sealed class GetProjectCatalogTotalsUseCase(IProjectRepository projects)
{
    public Task<ProjectCatalogTotals> ExecuteAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        projects.GetCatalogTotalsAsync(workspaceId, cancellationToken);
}

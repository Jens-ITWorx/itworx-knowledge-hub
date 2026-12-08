namespace ItWorx.KnowledgeHub.Application.Projects.UseCases;

public sealed class GetProjectUpdatesUseCase(IProjectRepository projects)
{
    public Task<ProjectUpdatesPage> ExecuteAsync(Guid projectId, string? cursor, int limit, CancellationToken cancellationToken) =>
        projects.GetUpdatesAsync(projectId, cursor, limit, cancellationToken);
}

using ItWorx.KnowledgeHub.Domain.Projects;

namespace ItWorx.KnowledgeHub.Application.Projects.UseCases;

public sealed class GetProjectMilestonesUseCase(IProjectRepository projects)
{
    public Task<IReadOnlyList<ProjectMilestone>> ExecuteAsync(Guid projectId, CancellationToken cancellationToken) =>
        projects.GetMilestonesAsync(projectId, cancellationToken);
}

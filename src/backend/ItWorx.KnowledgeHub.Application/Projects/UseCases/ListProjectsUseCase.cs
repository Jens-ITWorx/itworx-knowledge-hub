using ItWorx.KnowledgeHub.Domain.Projects;

namespace ItWorx.KnowledgeHub.Application.Projects.UseCases;

public sealed class ListProjectsUseCase(IProjectRepository projects)
{
    public Task<ProjectListPage> ExecuteAsync(
        Guid workspaceId, string? status, string? priority, Guid? ownerId, string? search,
        DateTimeOffset? updatedAfter, string? sort, string? cursor, int limit, CancellationToken cancellationToken)
    {
        ProjectLifecycleStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<ProjectLifecycleStatus>(status, ignoreCase: true, out var value))
        {
            parsedStatus = value;
        }

        ProjectPriority? parsedPriority = null;
        if (!string.IsNullOrWhiteSpace(priority) && Enum.TryParse<ProjectPriority>(priority, ignoreCase: true, out var priorityValue))
        {
            parsedPriority = priorityValue;
        }

        var parsedSort = string.Equals(sort, "updatedAt", StringComparison.OrdinalIgnoreCase)
            ? ProjectCatalogSort.UpdatedAt
            : ProjectCatalogSort.Name;
        return projects.ListAsync(
            workspaceId,
            new ProjectCatalogQuery(parsedStatus, parsedPriority, ownerId, search, updatedAfter, parsedSort),
            cursor,
            limit,
            cancellationToken);
    }
}

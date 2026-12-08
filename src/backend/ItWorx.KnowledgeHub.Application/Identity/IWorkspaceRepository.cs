using ItWorx.KnowledgeHub.Domain.Identity;

namespace ItWorx.KnowledgeHub.Application.Identity;

public interface IWorkspaceRepository
{
    Task<Guid?> GetDefaultWorkspaceIdAsync(CancellationToken cancellationToken);

    Task<Guid> CreateAsync(WorkspaceName name, DateTimeOffset createdAt, CancellationToken cancellationToken);
}

using ItWorx.KnowledgeHub.Domain.Identity;

namespace ItWorx.KnowledgeHub.Application.Identity;

public sealed record MembershipSummary(Guid UserId, WorkspaceRole Role);

public interface IWorkspaceMembershipRepository
{
    Task AddAsync(
        Guid workspaceId,
        Guid userId,
        WorkspaceRole role,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken);

    Task<WorkspaceRole?> GetRoleAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<MembershipSummary>> ListAsync(Guid workspaceId, CancellationToken cancellationToken);

    Task ChangeRoleAsync(
        Guid workspaceId,
        Guid userId,
        WorkspaceRole role,
        DateTimeOffset updatedAt,
        CancellationToken cancellationToken);
}

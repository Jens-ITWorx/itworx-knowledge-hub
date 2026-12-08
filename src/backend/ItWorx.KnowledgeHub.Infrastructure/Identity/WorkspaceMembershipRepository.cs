using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Identity;

public sealed class WorkspaceMembershipRepository(KnowledgeHubDbContext db) : IWorkspaceMembershipRepository
{
    public async Task AddAsync(
        Guid workspaceId,
        Guid userId,
        WorkspaceRole role,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken)
    {
        var membership = WorkspaceMembership.Create(workspaceId, userId, role, createdAt);
        db.WorkspaceMemberships.Add(membership);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<WorkspaceRole?> GetRoleAsync(
        Guid workspaceId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        return await db.WorkspaceMemberships
            .Where(membership => membership.WorkspaceId == workspaceId && membership.UserId == userId)
            .Select(membership => (WorkspaceRole?)membership.Role)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MembershipSummary>> ListAsync(
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        return await db.WorkspaceMemberships
            .Where(membership => membership.WorkspaceId == workspaceId)
            .Select(membership => new MembershipSummary(membership.UserId, membership.Role))
            .ToListAsync(cancellationToken);
    }

    public async Task ChangeRoleAsync(
        Guid workspaceId,
        Guid userId,
        WorkspaceRole role,
        DateTimeOffset updatedAt,
        CancellationToken cancellationToken)
    {
        var membership = await db.WorkspaceMemberships
            .FirstOrDefaultAsync(
                row => row.WorkspaceId == workspaceId && row.UserId == userId,
                cancellationToken);

        if (membership is null)
        {
            throw new InvalidOperationException(
                $"No membership exists for user {userId} in workspace {workspaceId}.");
        }

        membership.ChangeRole(role, updatedAt);
        await db.SaveChangesAsync(cancellationToken);
    }
}

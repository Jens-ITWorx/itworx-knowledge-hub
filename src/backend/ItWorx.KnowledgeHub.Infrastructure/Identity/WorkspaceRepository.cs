using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Identity;

public sealed class WorkspaceRepository(KnowledgeHubDbContext db) : IWorkspaceRepository
{
    public async Task<Guid?> GetDefaultWorkspaceIdAsync(CancellationToken cancellationToken)
    {
        // The first release has exactly one active (non-archived) workspace; "the
        // default workspace" is simply the oldest one that is not archived.
        var id = await db.Workspaces
            .Where(workspace => workspace.ArchivedAt == null)
            .OrderBy(workspace => workspace.CreatedAt)
            .Select(workspace => (Guid?)workspace.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return id;
    }

    public async Task<Guid> CreateAsync(
        WorkspaceName name,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken)
    {
        var workspace = Workspace.Create(name, createdAt);
        db.Workspaces.Add(workspace);
        await db.SaveChangesAsync(cancellationToken);
        return workspace.Id;
    }
}

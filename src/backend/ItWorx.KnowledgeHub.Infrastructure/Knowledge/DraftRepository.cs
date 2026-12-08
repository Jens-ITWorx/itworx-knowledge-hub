using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Knowledge;

public sealed class DraftRepository(KnowledgeHubDbContext db) : IDraftRepository
{
    public Task<Draft?> FindAsync(Guid workspaceId, Guid userId, string draftKey, CancellationToken cancellationToken) =>
        db.Drafts.FirstOrDefaultAsync(
            draft => draft.WorkspaceId == workspaceId && draft.UserId == userId && draft.DraftKey == draftKey,
            cancellationToken);

    public void Upsert(Draft draft)
    {
        if (db.Entry(draft).State == EntityState.Detached)
        {
            db.Drafts.Add(draft);
        }
    }

    public void Remove(Draft draft) => db.Drafts.Remove(draft);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge;

public interface IDraftRepository
{
    Task<Draft?> FindAsync(Guid workspaceId, Guid userId, string draftKey, CancellationToken cancellationToken);

    void Upsert(Draft draft);

    void Remove(Draft draft);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

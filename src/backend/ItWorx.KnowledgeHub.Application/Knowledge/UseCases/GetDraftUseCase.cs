using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed class GetDraftUseCase(IDraftRepository drafts)
{
    public Task<Draft?> ExecuteAsync(Guid workspaceId, Guid userId, string draftKey, CancellationToken cancellationToken) =>
        drafts.FindAsync(workspaceId, userId, draftKey, cancellationToken);
}

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed class DiscardDraftUseCase(IDraftRepository drafts)
{
    public async Task<bool> ExecuteAsync(Guid workspaceId, Guid userId, string draftKey, CancellationToken cancellationToken)
    {
        var draft = await drafts.FindAsync(workspaceId, userId, draftKey, cancellationToken);
        if (draft is null)
        {
            return false;
        }

        drafts.Remove(draft);
        await drafts.SaveChangesAsync(cancellationToken);
        return true;
    }
}

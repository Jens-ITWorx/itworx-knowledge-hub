using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record SaveDraftCommand(
    Guid WorkspaceId,
    Guid UserId,
    string DraftKey,
    Guid? PageId,
    long? BaseRevisionNumber,
    string Title,
    string Markdown,
    IReadOnlyList<string>? Tags,
    string? DocumentType,
    string? DocumentStatus,
    string? ChangeSummary);

/// <summary>Autosave never overwrites a newer published revision silently
/// (docs/27-acceptance-matrix.md, M2-A04): a draft is always stored alongside — never
/// instead of — the current published page, and the client is told via
/// <see cref="SaveDraftResult.BaseRevisionIsStale"/> when the page has moved on since
/// the draft's base revision, so it can offer a merge/discard choice.</summary>
public sealed class SaveDraftUseCase(IDraftRepository drafts, IPageRepository pages, TimeProvider timeProvider)
{
    private static readonly TimeSpan Lifespan = TimeSpan.FromDays(14);

    public async Task<SaveDraftResult> ExecuteAsync(SaveDraftCommand command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var draft = await drafts.FindAsync(command.WorkspaceId, command.UserId, command.DraftKey, cancellationToken);

        if (draft is null)
        {
            draft = Draft.Create(
                command.WorkspaceId,
                command.UserId,
                command.DraftKey,
                command.PageId,
                command.BaseRevisionNumber,
                command.Title,
                command.Markdown,
                command.Tags,
                command.DocumentType,
                command.DocumentStatus,
                command.ChangeSummary,
                now,
                Lifespan);
            drafts.Upsert(draft);
        }
        else
        {
            draft.Update(
                command.Title, command.Markdown, command.Tags, command.DocumentType, command.DocumentStatus,
                command.ChangeSummary, now, Lifespan);
        }

        await drafts.SaveChangesAsync(cancellationToken);

        var baseRevisionIsStale = false;
        if (command.PageId is { } pageId)
        {
            var currentPage = await pages.FindAsync(pageId, cancellationToken);
            baseRevisionIsStale = currentPage is not null
                && command.BaseRevisionNumber is { } baseRevision
                && currentPage.CurrentRevisionNumber != baseRevision;
        }

        return new SaveDraftResult(draft, baseRevisionIsStale);
    }
}

public sealed record SaveDraftResult(Draft Draft, bool BaseRevisionIsStale);

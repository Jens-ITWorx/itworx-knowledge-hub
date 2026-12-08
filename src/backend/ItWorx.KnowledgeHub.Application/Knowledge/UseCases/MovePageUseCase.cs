using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record MovePageCommand(
    Guid PageId,
    Guid? NewParentPageId,
    Guid? AfterSiblingId,
    string ExpectedETag,
    Guid ActorId,
    string? CorrelationId);

/// <summary>Handles both "move to a different parent" and "reorder among the same
/// siblings" — the latter is simply a move where the new parent equals the current
/// one.</summary>
public sealed class MovePageUseCase(IPageRepository pages, IAuditEventRecorder auditEvents, TimeProvider timeProvider)
{
    public async Task<PageOperationResult> ExecuteAsync(MovePageCommand command, CancellationToken cancellationToken)
    {
        var page = await pages.FindForUpdateAsync(command.PageId, command.ExpectedETag, cancellationToken);
        if (page is null)
        {
            return PageOperationResult.Failure(PageOperationStatus.NotFound);
        }

        if (page.IsTrashed)
        {
            return PageOperationResult.Failure(PageOperationStatus.Trashed);
        }

        if (command.NewParentPageId is { } newParentId)
        {
            var newParent = await pages.FindAsync(newParentId, cancellationToken);
            if (newParent is null || newParent.IsTrashed)
            {
                return PageOperationResult.Failure(
                    PageOperationStatus.ValidationFailed,
                    ["Nieuwe bovenliggende pagina bestaat niet."]);
            }

            if (await pages.IsSameOrDescendantAsync(page.Id, newParentId, cancellationToken))
            {
                return PageOperationResult.Failure(
                    PageOperationStatus.Cycle,
                    ["Een pagina kan niet onder zichzelf of een eigen subpagina worden verplaatst."]);
            }
        }

        var siblings = (await pages.GetSiblingsAsync(
                page.WorkspaceId, command.NewParentPageId, includeTrashed: false, cancellationToken))
            .Where(sibling => sibling.Id != page.Id)
            .ToList();

        SortKey newSortKey;
        if (command.AfterSiblingId is null)
        {
            newSortKey = siblings.Count == 0
                ? SortKey.First()
                : SortKey.Between(null, siblings[0].SortKey);
        }
        else
        {
            var afterIndex = siblings.FindIndex(sibling => sibling.Id == command.AfterSiblingId);
            if (afterIndex < 0)
            {
                return PageOperationResult.Failure(
                    PageOperationStatus.ValidationFailed,
                    ["Referentiepagina voor volgorde bestaat niet in deze reeks."]);
            }

            var lower = siblings[afterIndex].SortKey;
            var upper = afterIndex + 1 < siblings.Count ? siblings[afterIndex + 1].SortKey : null;
            newSortKey = SortKey.Between(lower, upper);
        }

        var now = timeProvider.GetUtcNow();
        page.MoveTo(command.NewParentPageId, newSortKey, command.ActorId, now);

        try
        {
            await pages.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return PageOperationResult.Failure(PageOperationStatus.ConcurrencyConflict);
        }

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                command.ActorId,
                Source: "web",
                Action: "page.moved",
                TargetType: "page",
                TargetId: page.Id.ToString(),
                Summary: "Pagina verplaatst/herordend.",
                command.CorrelationId,
                now),
            cancellationToken);

        var etag = await pages.GetETagAsync(page.Id, cancellationToken);
        return PageOperationResult.Success(etag!);
    }
}

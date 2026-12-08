using ItWorx.KnowledgeHub.Application.Migration;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.LeafWiki;

public sealed class PageRollbackRepository(KnowledgeHubDbContext db) : IPageRollbackRepository
{
    public async Task<(int Removed, int Preserved)> RemoveUneditedImportedPagesAsync(
        IReadOnlyList<Guid> pageIds, Guid importActorId, CancellationToken cancellationToken)
    {
        if (pageIds.Count == 0)
        {
            return (0, 0);
        }

        var candidates = await db.Pages.AsNoTracking()
            .Where(page => pageIds.Contains(page.Id))
            .Select(page => new { page.Id, page.CurrentRevisionNumber, page.UpdatedBy })
            .ToListAsync(cancellationToken);

        // "Never edited since import" — still exactly revision 1, still attributed to
        // the import's own actor. Anything else (edited, moved, republished by a
        // human) is preserved, not deleted (docs/17-leafwiki-migration.md).
        var removableIds = candidates
            .Where(page => page.CurrentRevisionNumber == 1 && page.UpdatedBy == importActorId)
            .Select(page => page.Id)
            .ToList();
        var preservedCount = candidates.Count - removableIds.Count;

        if (removableIds.Count == 0)
        {
            return (0, preservedCount);
        }

        await db.AttachmentUsages.Where(usage => usage.PageId != null && removableIds.Contains(usage.PageId!.Value))
            .ExecuteDeleteAsync(cancellationToken);
        await db.Drafts.Where(draft => draft.PageId != null && removableIds.Contains(draft.PageId!.Value))
            .ExecuteDeleteAsync(cancellationToken);
        await db.PageLinks.Where(link => removableIds.Contains(link.SourcePageId)
                || (link.TargetPageId != null && removableIds.Contains(link.TargetPageId.Value)))
            .ExecuteDeleteAsync(cancellationToken);
        await db.PageRevisions.Where(revision => removableIds.Contains(revision.PageId))
            .ExecuteDeleteAsync(cancellationToken);
        var removed = await db.Pages.Where(page => removableIds.Contains(page.Id))
            .ExecuteDeleteAsync(cancellationToken);

        return (removed, preservedCount);
    }

    public async Task<int> RemoveOrphanedImportedAttachmentsAsync(IReadOnlyList<Guid> attachmentReferenceIds, CancellationToken cancellationToken)
    {
        if (attachmentReferenceIds.Count == 0)
        {
            return 0;
        }

        var stillUsedIds = await db.AttachmentUsages.AsNoTracking()
            .Where(usage => attachmentReferenceIds.Contains(usage.AttachmentReferenceId))
            .Select(usage => usage.AttachmentReferenceId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var orphanedIds = attachmentReferenceIds.Except(stillUsedIds).ToList();
        if (orphanedIds.Count == 0)
        {
            return 0;
        }

        return await db.AttachmentReferences.Where(reference => orphanedIds.Contains(reference.Id))
            .ExecuteDeleteAsync(cancellationToken);
    }
}

using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Knowledge;

public sealed class BranchOperationRepository(KnowledgeHubDbContext db) : IBranchOperationRepository
{
    public async Task<IReadOnlyList<Page>?> FindBranchAsync(Guid workspaceId, Guid rootPageId, int limit, bool track, CancellationToken cancellationToken)
    {
        // Root first, then breadth-first by depth and tree order. Trashed descendants (and
        // everything below them) are left out: a trashed page is not part of the live tree.
        // The depth guard protects against a corrupt cycle; the tree itself prevents them.
        var take = Math.Max(1, limit) + 1;
        var ids = await db.Database
            .SqlQuery<Guid>($"""
                WITH RECURSIVE branch AS (
                    SELECT p.id, p.sort_key, 0 AS depth
                    FROM pages p
                    WHERE p.id = {rootPageId} AND p.workspace_id = {workspaceId}
                    UNION ALL
                    SELECT c.id, c.sort_key, b.depth + 1
                    FROM pages c
                    JOIN branch b ON c.parent_page_id = b.id
                    WHERE c.workspace_id = {workspaceId} AND c.trashed_at IS NULL AND b.depth < 100
                )
                SELECT id AS "Value" FROM branch ORDER BY depth, sort_key, id LIMIT {take}
                """)
            .ToListAsync(cancellationToken);
        if (ids.Count == 0)
        {
            return null;
        }

        var query = db.Pages.Where(page => page.WorkspaceId == workspaceId && ids.Contains(page.Id));
        var pages = await (track ? query : query.AsNoTracking()).ToListAsync(cancellationToken);
        var order = ids.Select((id, index) => (id, index)).ToDictionary(pair => pair.id, pair => pair.index);
        return pages.OrderBy(page => order[page.Id]).ToList();
    }

    public async Task<IReadOnlyList<Page>> FindPagesAsync(Guid workspaceId, IReadOnlyCollection<Guid> pageIds, CancellationToken cancellationToken) =>
        await db.Pages.Where(page => page.WorkspaceId == workspaceId && pageIds.Contains(page.Id)).ToListAsync(cancellationToken);

    public void Add(BranchOperation operation) => db.BranchOperations.Add(operation);

    public void AddRevision(PageRevision revision) => db.PageRevisions.Add(revision);

    public Task<BranchOperation?> FindOperationAsync(Guid workspaceId, Guid operationId, CancellationToken cancellationToken) =>
        db.BranchOperations
            .Include(operation => operation.Items)
            .SingleOrDefaultAsync(operation => operation.WorkspaceId == workspaceId && operation.Id == operationId, cancellationToken);

    public async Task<IReadOnlyList<BranchOperationSummary>> ListOperationsAsync(Guid workspaceId, int limit, CancellationToken cancellationToken) =>
        await (
                from operation in db.BranchOperations.AsNoTracking()
                join user in db.Users.AsNoTracking() on operation.CreatedBy equals user.Id into users
                from user in users.DefaultIfEmpty()
                where operation.WorkspaceId == workspaceId
                orderby operation.CreatedAt descending, operation.Id
                select new BranchOperationSummary(
                    operation.Id, operation.Kind, operation.RootPageId, operation.RootTitle, operation.TargetStatus, operation.LabelsValue,
                    operation.AffectedPageCount, operation.SkippedPageCount, user == null ? null : user.DisplayName, operation.CreatedAt, operation.UndoneAt))
            .Take(Math.Clamp(limit, 1, 100))
            .ToListAsync(cancellationToken);

    public async Task<bool> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}

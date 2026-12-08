using ItWorx.KnowledgeHub.Application.PersonalKnowledge;
using ItWorx.KnowledgeHub.Domain.PersonalKnowledge;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ItWorx.KnowledgeHub.Infrastructure.PersonalKnowledge;

public sealed class PersonalKnowledgeRepository(KnowledgeHubDbContext db) : IPersonalKnowledgeRepository
{
    public Task<PersonalFavorites?> FindFavoritesAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken) =>
        db.PersonalFavorites
            .Include(collection => collection.Items)
            .SingleOrDefaultAsync(
                collection => collection.WorkspaceId == workspaceId && collection.UserId == userId,
                cancellationToken);

    public async Task<int> GetFavoritesVersionAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken) =>
        await db.PersonalFavorites
            .AsNoTracking()
            .Where(collection => collection.WorkspaceId == workspaceId && collection.UserId == userId)
            .Select(collection => (int?)collection.Version)
            .SingleOrDefaultAsync(cancellationToken) ?? 0;

    public void AddFavorites(PersonalFavorites collection) => db.PersonalFavorites.Add(collection);

    public async Task<IReadOnlyList<PersonalPageEntry>> GetFavoritePagesAsync(
        Guid workspaceId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var rows = await (
                from favorite in db.FavoritePages.AsNoTracking()
                join page in db.Pages.AsNoTracking() on favorite.PageId equals page.Id
                where favorite.WorkspaceId == workspaceId
                    && favorite.UserId == userId
                    && page.WorkspaceId == workspaceId
                    && page.TrashedAt == null
                orderby page.TitleValue, page.Id
                select new PersonalPageEntry(
                    page.Id, page.ParentPageId, page.TitleValue, page.SlugValue, page.DocumentType, favorite.FavoritedAt))
            .ToListAsync(cancellationToken);
        return rows;
    }

    public async Task<bool> SaveFavoritesAsync(CancellationToken cancellationToken)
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
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Two first writes may both observe "no collection" and insert version 1.
            // The primary-key winner stays authoritative; the loser gets a 412.
            db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task RecordVisitAsync(
        Guid workspaceId,
        Guid userId,
        Guid pageId,
        DateTimeOffset visitedAt,
        int retain,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Upsert keeps exactly one row per page; GREATEST keeps a late, older request
        // from moving a page backwards in the history.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO recent_page_visits (workspace_id, user_id, page_id, visited_at)
            VALUES ({workspaceId}, {userId}, {pageId}, {visitedAt})
            ON CONFLICT (workspace_id, user_id, page_id)
            DO UPDATE SET visited_at = GREATEST(recent_page_visits.visited_at, EXCLUDED.visited_at)
            """,
            cancellationToken);

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            DELETE FROM recent_page_visits
            WHERE workspace_id = {workspaceId}
              AND user_id = {userId}
              AND page_id NOT IN (
                  SELECT kept.page_id
                  FROM recent_page_visits AS kept
                  WHERE kept.workspace_id = {workspaceId} AND kept.user_id = {userId}
                  ORDER BY kept.visited_at DESC, kept.page_id DESC
                  LIMIT {retain})
            """,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PersonalPageEntry>> GetRecentPagesAsync(
        Guid workspaceId,
        Guid userId,
        int limit,
        CancellationToken cancellationToken)
    {
        var rows = await (
                from visit in db.RecentPageVisits.AsNoTracking()
                join page in db.Pages.AsNoTracking() on visit.PageId equals page.Id
                where visit.WorkspaceId == workspaceId
                    && visit.UserId == userId
                    && page.WorkspaceId == workspaceId
                    && page.TrashedAt == null
                orderby visit.VisitedAt descending, visit.PageId descending
                select new PersonalPageEntry(
                    page.Id, page.ParentPageId, page.TitleValue, page.SlugValue, page.DocumentType, visit.VisitedAt))
            .Take(limit)
            .ToListAsync(cancellationToken);
        return rows;
    }
}

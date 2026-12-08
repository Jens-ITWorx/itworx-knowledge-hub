using System.Globalization;
using System.Text;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Projects;
using ItWorx.KnowledgeHub.Domain.Projects;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Projects;

public sealed class ProjectRepository(KnowledgeHubDbContext db) : IProjectRepository
{
    private const int GuidWidth = 36;

    public Task<Project?> FindAsync(Guid projectId, CancellationToken cancellationToken) =>
        db.Projects.FirstOrDefaultAsync(project => project.Id == projectId, cancellationToken);

    public async Task<string?> GetETagAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var xmin = await db.Projects.AsNoTracking()
            .Where(project => project.Id == projectId)
            .Select(project => (uint?)EF.Property<uint>(project, "xmin"))
            .FirstOrDefaultAsync(cancellationToken);

        return xmin?.ToString(CultureInfo.InvariantCulture);
    }

    public async Task<Project?> FindForUpdateAsync(Guid projectId, string expectedETag, CancellationToken cancellationToken)
    {
        if (!uint.TryParse(expectedETag, NumberStyles.None, CultureInfo.InvariantCulture, out var expectedXmin))
        {
            return null;
        }

        var project = await db.Projects.FirstOrDefaultAsync(row => row.Id == projectId, cancellationToken);
        if (project is null)
        {
            return null;
        }

        db.Entry(project).Property("xmin").OriginalValue = expectedXmin;
        return project;
    }

    public async Task<bool> SlugExistsAsync(Guid workspaceId, string slug, Guid? excludingProjectId, CancellationToken cancellationToken)
    {
        var query = db.Projects.AsNoTracking().Where(project => project.WorkspaceId == workspaceId && project.Slug == slug);
        if (excludingProjectId is { } excluding)
        {
            query = query.Where(project => project.Id != excluding);
        }

        return await query.AnyAsync(cancellationToken);
    }

    public async Task<ProjectListPage> ListAsync(
        Guid workspaceId, ProjectCatalogQuery catalogQuery, string? cursor, int limit, CancellationToken cancellationToken)
    {
        var boundedLimit = Math.Clamp(limit, 1, 200);
        var query = db.Projects.AsNoTracking().Where(project => project.WorkspaceId == workspaceId);

        if (catalogQuery.Status is { } filterStatus)
        {
            query = query.Where(project => project.Status == filterStatus);
        }
        if (catalogQuery.Priority is { } filterPriority)
        {
            query = query.Where(project => project.Priority == filterPriority);
        }
        if (catalogQuery.OwnerId is { } ownerId)
        {
            query = query.Where(project => project.OwnerId == ownerId);
        }
        if (!string.IsNullOrWhiteSpace(catalogQuery.Search))
        {
            var pattern = $"%{catalogQuery.Search.Trim()}%";
            query = query.Where(project =>
                EF.Functions.ILike(project.Name, pattern) || EF.Functions.ILike(project.Summary, pattern));
        }
        if (catalogQuery.UpdatedAfter is { } updatedAfter)
        {
            query = query.Where(project => project.UpdatedAt >= updatedAfter);
        }

        // Counted once, before either sort branch narrows the query with its cursor
        // predicate, so both orderings report the same filtered total.
        var totalCount = await query.CountAsync(cancellationToken);

        if (catalogQuery.Sort == ProjectCatalogSort.UpdatedAt)
        {
            if (TryDecodeUpdatedCursor(cursor, out var beforeUpdatedAt, out var afterId))
            {
                query = query.Where(project =>
                    project.UpdatedAt < beforeUpdatedAt
                    || (project.UpdatedAt == beforeUpdatedAt && project.Id.CompareTo(afterId) > 0));
            }

            var updatedRows = await query
                .OrderByDescending(project => project.UpdatedAt)
                .ThenBy(project => project.Id)
                .Take(boundedLimit + 1)
                .ToListAsync(cancellationToken);
            var updatedHasMore = updatedRows.Count > boundedLimit;
            var updatedItems = updatedHasMore ? updatedRows[..boundedLimit] : updatedRows;
            var updatedCursor = updatedHasMore
                ? EncodeUpdatedCursor(updatedItems[^1].UpdatedAt, updatedItems[^1].Id)
                : null;
            return new ProjectListPage(updatedItems, updatedCursor, totalCount);
        }

        if (TryDecodeCursor(cursor, out var afterName, out var nameAfterId))
        {
            query = query.Where(project =>
                project.Name.CompareTo(afterName) > 0
                || (project.Name == afterName && project.Id.CompareTo(nameAfterId) > 0));
        }
        var rows = await query
            .OrderBy(project => project.Name)
            .ThenBy(project => project.Id)
            .Take(boundedLimit + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > boundedLimit;
        var items = hasMore ? rows[..boundedLimit] : rows;
        var nextCursor = hasMore ? EncodeCursor(items[^1].Name, items[^1].Id) : null;

        return new ProjectListPage(items, nextCursor, totalCount);
    }

    public async Task<ProjectCatalogTotals> GetCatalogTotalsAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var query = db.Projects.AsNoTracking().Where(project => project.WorkspaceId == workspaceId);
        var totalCount = await query.CountAsync(cancellationToken);
        var activeCount = await query.CountAsync(project =>
            project.Status == ProjectLifecycleStatus.Active
            || project.Status == ProjectLifecycleStatus.Planned
            || project.Status == ProjectLifecycleStatus.Maintenance,
            cancellationToken);
        return new ProjectCatalogTotals(totalCount, activeCount);
    }

    public async Task<IReadOnlyList<ProjectDocument>> GetDocumentsAsync(Guid projectId, CancellationToken cancellationToken) =>
        await db.ProjectDocuments.AsNoTracking()
            .Where(document => document.ProjectId == projectId)
            .OrderBy(document => document.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task<ProjectDocument?> FindDocumentAsync(Guid documentId, CancellationToken cancellationToken) =>
        db.ProjectDocuments.FirstOrDefaultAsync(document => document.Id == documentId, cancellationToken);

    public Task<bool> DocumentLinkExistsAsync(Guid projectId, Guid pageId, ProjectDocumentRole role, CancellationToken cancellationToken) =>
        db.ProjectDocuments.AsNoTracking()
            .AnyAsync(document => document.ProjectId == projectId && document.PageId == pageId && document.Role == role, cancellationToken);

    public async Task<ProjectUpdatesPage> GetUpdatesAsync(Guid projectId, string? cursor, int limit, CancellationToken cancellationToken)
    {
        var boundedLimit = Math.Clamp(limit, 1, 200);
        var query = db.ProjectUpdates.AsNoTracking().Where(update => update.ProjectId == projectId);

        if (TryDecodeTimeCursor(cursor, out var beforeOccurredAt, out var beforeId))
        {
            query = query.Where(update =>
                update.OccurredAt < beforeOccurredAt
                || (update.OccurredAt == beforeOccurredAt && update.Id.CompareTo(beforeId) < 0));
        }

        var rows = await query
            .OrderByDescending(update => update.OccurredAt)
            .ThenByDescending(update => update.Id)
            .Take(boundedLimit + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > boundedLimit;
        var items = hasMore ? rows[..boundedLimit] : rows;
        var nextCursor = hasMore ? EncodeTimeCursor(items[^1].OccurredAt, items[^1].Id) : null;

        return new ProjectUpdatesPage(items, nextCursor);
    }

    public Task<ProjectUpdate?> FindUpdateAsync(Guid updateId, CancellationToken cancellationToken) =>
        db.ProjectUpdates.FirstOrDefaultAsync(update => update.Id == updateId, cancellationToken);

    public async Task<IReadOnlyList<ProjectMilestone>> GetMilestonesAsync(Guid projectId, CancellationToken cancellationToken) =>
        await db.ProjectMilestones.AsNoTracking()
            .Where(milestone => milestone.ProjectId == projectId)
            .OrderBy(milestone => milestone.SortKeyValue)
            .ThenBy(milestone => milestone.Id)
            .ToListAsync(cancellationToken);

    public Task<ProjectMilestone?> FindMilestoneAsync(Guid milestoneId, CancellationToken cancellationToken) =>
        db.ProjectMilestones.FirstOrDefaultAsync(milestone => milestone.Id == milestoneId, cancellationToken);

    public async Task<string?> GetMilestoneETagAsync(Guid milestoneId, CancellationToken cancellationToken)
    {
        var xmin = await db.ProjectMilestones.AsNoTracking()
            .Where(milestone => milestone.Id == milestoneId)
            .Select(milestone => (uint?)EF.Property<uint>(milestone, "xmin"))
            .FirstOrDefaultAsync(cancellationToken);

        return xmin?.ToString(CultureInfo.InvariantCulture);
    }

    public async Task<ProjectMilestone?> FindMilestoneForUpdateAsync(Guid milestoneId, string expectedETag, CancellationToken cancellationToken)
    {
        if (!uint.TryParse(expectedETag, NumberStyles.None, CultureInfo.InvariantCulture, out var expectedXmin))
        {
            return null;
        }

        var milestone = await db.ProjectMilestones.FirstOrDefaultAsync(row => row.Id == milestoneId, cancellationToken);
        if (milestone is null)
        {
            return null;
        }

        db.Entry(milestone).Property("xmin").OriginalValue = expectedXmin;
        return milestone;
    }

    public void Add(Project project) => db.Projects.Add(project);

    public void AddDocument(ProjectDocument document) => db.ProjectDocuments.Add(document);

    public void RemoveDocument(ProjectDocument document) => db.ProjectDocuments.Remove(document);

    public void AddUpdate(ProjectUpdate update) => db.ProjectUpdates.Add(update);

    public void AddMilestone(ProjectMilestone milestone) => db.ProjectMilestones.Add(milestone);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            db.ChangeTracker.Clear();
            var entityId = ex.Entries.Count > 0
                ? ex.Entries[0].Entity switch
                {
                    Project project => project.Id,
                    ProjectMilestone milestone => milestone.Id,
                    _ => Guid.Empty
                }
                : Guid.Empty;
            throw new ConcurrencyConflictException(entityId);
        }
    }

    private static string EncodeCursor(string name, Guid id) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(name.Length.ToString(CultureInfo.InvariantCulture) + ":" + name + id.ToString("D", CultureInfo.InvariantCulture)));

    private static bool TryDecodeCursor(string? cursor, out string name, out Guid id)
    {
        name = string.Empty;
        id = Guid.Empty;

        if (string.IsNullOrEmpty(cursor))
        {
            return false;
        }

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            var separatorIndex = decoded.IndexOf(':', StringComparison.Ordinal);
            if (separatorIndex < 0 || !int.TryParse(decoded[..separatorIndex], NumberStyles.None, CultureInfo.InvariantCulture, out var nameLength))
            {
                return false;
            }

            var remainder = decoded[(separatorIndex + 1)..];
            if (remainder.Length != nameLength + GuidWidth || !Guid.TryParse(remainder[nameLength..], out id))
            {
                id = Guid.Empty;
                return false;
            }

            name = remainder[..nameLength];
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static string EncodeTimeCursor(DateTimeOffset occurredAt, Guid id) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(
            occurredAt.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) + ":" + id.ToString("D", CultureInfo.InvariantCulture)));

    private static bool TryDecodeTimeCursor(string? cursor, out DateTimeOffset occurredAt, out Guid id)
    {
        occurredAt = default;
        id = Guid.Empty;

        if (string.IsNullOrEmpty(cursor))
        {
            return false;
        }

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            var parts = decoded.Split(':', 2);
            if (parts.Length != 2
                || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var unixMillis)
                || !Guid.TryParse(parts[1], out id))
            {
                id = Guid.Empty;
                return false;
            }

            occurredAt = DateTimeOffset.FromUnixTimeMilliseconds(unixMillis);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    // Project catalog recency uses the same stable timestamp+id cursor shape as the
    // append-only update timeline, but keeps a distinct name so callers cannot mix
    // the two ordering contracts accidentally.
    private static string EncodeUpdatedCursor(DateTimeOffset updatedAt, Guid id) =>
        EncodeTimeCursor(updatedAt, id);

    private static bool TryDecodeUpdatedCursor(string? cursor, out DateTimeOffset updatedAt, out Guid id) =>
        TryDecodeTimeCursor(cursor, out updatedAt, out id);
}

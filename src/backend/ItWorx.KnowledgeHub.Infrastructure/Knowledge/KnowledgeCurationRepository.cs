using System.Globalization;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Knowledge;

public sealed class TagCurationRepository(KnowledgeHubDbContext db) : ITagCurationRepository
{
    public async Task<IReadOnlyList<TagUsage>> ListTagsAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var rows = await db.Pages.AsNoTracking()
            .Where(page => page.WorkspaceId == workspaceId && page.TagsValue.Length > 0)
            .Select(page => new { page.TagsValue, Trashed = page.TrashedAt != null })
            .ToListAsync(cancellationToken);

        var groups = new Dictionary<string, (Dictionary<string, int> Casings, int Active, int Trashed)>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            foreach (var tag in row.TagsValue)
            {
                if (!groups.TryGetValue(tag, out var group))
                {
                    group = (new Dictionary<string, int>(StringComparer.Ordinal), 0, 0);
                }

                group.Casings[tag] = group.Casings.GetValueOrDefault(tag) + 1;
                group = row.Trashed ? (group.Casings, group.Active, group.Trashed + 1) : (group.Casings, group.Active + 1, group.Trashed);
                groups[tag] = group;
            }
        }

        return groups.Values
            .Select(group => new TagUsage(
                group.Casings.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal).First().Key,
                group.Active,
                group.Trashed))
            .OrderBy(usage => usage.Tag, StringComparer.Create(CultureInfo.GetCultureInfo("nl-BE"), ignoreCase: true))
            .ToList();
    }

    public async Task<IReadOnlyList<Page>> FindPagesWithAnyTagAsync(
        Guid workspaceId, IReadOnlyCollection<string> tags, bool track, CancellationToken cancellationToken)
    {
        var lowered = tags.Select(tag => tag.ToLowerInvariant()).Distinct().ToArray();
        var ids = await db.Database
            .SqlQuery<Guid>($"""
                SELECT p.id AS "Value" FROM pages p
                WHERE p.workspace_id = {workspaceId}
                  AND EXISTS (SELECT 1 FROM unnest(p.tags) AS t(tag) WHERE lower(t.tag) = ANY({lowered}))
                """)
            .ToListAsync(cancellationToken);
        if (ids.Count == 0)
        {
            return [];
        }

        var query = db.Pages.Where(page => page.WorkspaceId == workspaceId && ids.Contains(page.Id));
        return await (track ? query : query.AsNoTracking()).OrderBy(page => page.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Page>> FindPagesAsync(Guid workspaceId, IReadOnlyCollection<Guid> pageIds, CancellationToken cancellationToken) =>
        await db.Pages.Where(page => page.WorkspaceId == workspaceId && pageIds.Contains(page.Id)).ToListAsync(cancellationToken);

    public void Add(TagOperation operation) => db.TagOperations.Add(operation);

    public Task<TagOperation?> FindOperationAsync(Guid workspaceId, Guid operationId, CancellationToken cancellationToken) =>
        db.TagOperations
            .Include(operation => operation.Items)
            .SingleOrDefaultAsync(operation => operation.WorkspaceId == workspaceId && operation.Id == operationId, cancellationToken);

    public async Task<IReadOnlyList<TagOperationSummary>> ListOperationsAsync(Guid workspaceId, int limit, CancellationToken cancellationToken) =>
        await (
                from operation in db.TagOperations.AsNoTracking()
                join user in db.Users.AsNoTracking() on operation.CreatedBy equals user.Id into users
                from user in users.DefaultIfEmpty()
                where operation.WorkspaceId == workspaceId
                orderby operation.CreatedAt descending, operation.Id
                select new TagOperationSummary(
                    operation.Id, operation.Kind, operation.SourceTagsValue, operation.TargetTag, operation.AffectedPageCount,
                    operation.CreatedBy, user == null ? null : user.DisplayName, operation.CreatedAt, operation.UndoneAt))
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

public sealed class PageReviewQueueReader(KnowledgeHubDbContext db) : IPageReviewQueueReader
{
    public async Task<ReviewQueueSummary> GetSummaryAsync(Guid workspaceId, DateTimeOffset dueBefore, CancellationToken cancellationToken)
    {
        var pages = db.Pages.AsNoTracking().Where(page => page.WorkspaceId == workspaceId && page.TrashedAt == null);
        var counts = await pages
            .GroupBy(_ => 1)
            .Select(group => new
            {
                Never = group.Count(page => page.ReviewedRevisionNumber == null),
                Outdated = group.Count(page => page.ReviewedRevisionNumber != null && page.ReviewedRevisionNumber != page.CurrentRevisionNumber),
                Due = group.Count(page => page.ReviewedRevisionNumber == page.CurrentRevisionNumber && page.ReviewedAt < dueBefore),
                Total = group.Count()
            })
            .SingleOrDefaultAsync(cancellationToken);
        return counts is null
            ? new ReviewQueueSummary(0, 0, 0, 0)
            : new ReviewQueueSummary(counts.Never, counts.Outdated, counts.Due, counts.Total - counts.Never - counts.Outdated - counts.Due);
    }

    public async Task<ReviewQueueResult?> ListAsync(
        Guid workspaceId,
        ReviewQueueState state,
        DateTimeOffset dueBefore,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var take = Math.Clamp(limit, 1, 100);
        DateTimeOffset afterKey = state == ReviewQueueState.Due ? DateTimeOffset.MinValue : DateTimeOffset.MaxValue;
        var afterId = state == ReviewQueueState.Due ? Guid.Empty : Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        if (!string.IsNullOrEmpty(cursor))
        {
            if (!TryDecodeCursor(cursor, out afterKey, out afterId))
            {
                return null;
            }
        }

        // Never and Outdated: most recently changed first. Due: oldest review first.
        // Keyset pagination on (key, id), with ids compared as uuid in PostgreSQL. Column
        // aliases are snake_case because SqlQuery maps through the model's naming convention.
        var rows = state switch
        {
            ReviewQueueState.Never => await QueryAsync($"""
                SELECT p.id AS page_id, p.title AS title, p.slug AS slug, p.document_type AS document_type,
                       parent.title AS parent_title, p.updated_at AS updated_at, p.current_revision_number AS current_revision_number,
                       p.reviewed_at AS reviewed_at, p.reviewed_revision_number AS reviewed_revision_number, p.updated_at AS sort_key
                FROM pages p LEFT JOIN pages parent ON parent.id = p.parent_page_id
                WHERE p.workspace_id = {workspaceId} AND p.trashed_at IS NULL AND p.reviewed_revision_number IS NULL
                  AND (p.updated_at, p.id) < ({afterKey}, {afterId})
                ORDER BY p.updated_at DESC, p.id DESC
                LIMIT {take + 1}
                """, cancellationToken),
            ReviewQueueState.Outdated => await QueryAsync($"""
                SELECT p.id AS page_id, p.title AS title, p.slug AS slug, p.document_type AS document_type,
                       parent.title AS parent_title, p.updated_at AS updated_at, p.current_revision_number AS current_revision_number,
                       p.reviewed_at AS reviewed_at, p.reviewed_revision_number AS reviewed_revision_number, p.updated_at AS sort_key
                FROM pages p LEFT JOIN pages parent ON parent.id = p.parent_page_id
                WHERE p.workspace_id = {workspaceId} AND p.trashed_at IS NULL AND p.reviewed_revision_number IS NOT NULL
                  AND p.reviewed_revision_number <> p.current_revision_number
                  AND (p.updated_at, p.id) < ({afterKey}, {afterId})
                ORDER BY p.updated_at DESC, p.id DESC
                LIMIT {take + 1}
                """, cancellationToken),
            _ => await QueryAsync($"""
                SELECT p.id AS page_id, p.title AS title, p.slug AS slug, p.document_type AS document_type,
                       parent.title AS parent_title, p.updated_at AS updated_at, p.current_revision_number AS current_revision_number,
                       p.reviewed_at AS reviewed_at, p.reviewed_revision_number AS reviewed_revision_number, p.reviewed_at AS sort_key
                FROM pages p LEFT JOIN pages parent ON parent.id = p.parent_page_id
                WHERE p.workspace_id = {workspaceId} AND p.trashed_at IS NULL
                  AND p.reviewed_revision_number = p.current_revision_number AND p.reviewed_at < {dueBefore}
                  AND (p.reviewed_at, p.id) > ({afterKey}, {afterId})
                ORDER BY p.reviewed_at ASC, p.id ASC
                LIMIT {take + 1}
                """, cancellationToken)
        };

        var page = rows.Take(take).ToList();
        var next = rows.Count > take ? EncodeCursor(page[^1].SortKey, page[^1].PageId) : null;
        return new ReviewQueueResult(
            page.Select(row => new ReviewQueueItem(
                row.PageId, row.Title, row.Slug, (DocumentType)row.DocumentType, row.ParentTitle, row.UpdatedAt,
                row.CurrentRevisionNumber, row.ReviewedAt, row.ReviewedRevisionNumber)).ToList(),
            next);
    }

    private Task<List<ReviewQueueRow>> QueryAsync(FormattableString sql, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<ReviewQueueRow>(sql).ToListAsync(cancellationToken);

    private static string EncodeCursor(DateTimeOffset key, Guid id) =>
        Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(
            $"{key.UtcTicks.ToString(CultureInfo.InvariantCulture)}:{id:N}"))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static bool TryDecodeCursor(string cursor, out DateTimeOffset key, out Guid id)
    {
        key = default;
        id = default;
        try
        {
            var padded = cursor.Replace('-', '+').Replace('_', '/');
            padded += new string('=', (4 - padded.Length % 4) % 4);
            var parts = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(padded)).Split(':');
            if (parts.Length != 2
                || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                || ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks
                || !Guid.TryParseExact(parts[1], "N", out id))
            {
                return false;
            }

            key = new DateTimeOffset(ticks, TimeSpan.Zero);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private sealed record ReviewQueueRow(
        Guid PageId,
        string Title,
        string Slug,
        short DocumentType,
        string? ParentTitle,
        DateTimeOffset UpdatedAt,
        long CurrentRevisionNumber,
        DateTimeOffset? ReviewedAt,
        long? ReviewedRevisionNumber,
        DateTimeOffset SortKey);
}

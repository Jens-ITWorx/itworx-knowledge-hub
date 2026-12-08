using System.Globalization;
using System.Text;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ItWorx.KnowledgeHub.Infrastructure.Knowledge;

public sealed class PageRepository(KnowledgeHubDbContext db) : IPageRepository
{
    // SortKey.Value is always exactly 12 fixed-width digit characters, and
    // Guid.ToString("D") is always exactly 36 characters, so a cursor can concatenate
    // the two and split them back apart positionally without a delimiter.
    private const int SortKeyWidth = 12;
    private const int GuidWidth = 36;

    public Task<Page?> FindAsync(Guid pageId, CancellationToken cancellationToken) =>
        db.Pages.FirstOrDefaultAsync(page => page.Id == pageId, cancellationToken);

    public async Task<string?> GetETagAsync(Guid pageId, CancellationToken cancellationToken)
    {
        // Read without attaching a tracked entity to this DbContext, so a subsequent
        // FindForUpdateAsync call in the same request still gets a clean load.
        var xmin = await db.Pages
            .AsNoTracking()
            .Where(page => page.Id == pageId)
            .Select(page => (uint?)EF.Property<uint>(page, "xmin"))
            .FirstOrDefaultAsync(cancellationToken);

        return xmin?.ToString(CultureInfo.InvariantCulture);
    }

    public async Task<Page?> FindForUpdateAsync(Guid pageId, string expectedETag, CancellationToken cancellationToken)
    {
        if (!uint.TryParse(expectedETag, NumberStyles.None, CultureInfo.InvariantCulture, out var expectedXmin))
        {
            return null;
        }

        var page = await db.Pages.FirstOrDefaultAsync(row => row.Id == pageId, cancellationToken);
        if (page is null)
        {
            return null;
        }

        db.Entry(page).Property("xmin").OriginalValue = expectedXmin;
        return page;
    }

    public async Task<PageChildrenPage> GetChildrenAsync(
        Guid workspaceId,
        Guid? parentPageId,
        bool includeTrashed,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var boundedLimit = Math.Clamp(limit, 1, 200);

        var query = db.Pages.AsNoTracking()
            .Where(page => page.WorkspaceId == workspaceId && page.ParentPageId == parentPageId);

        if (!includeTrashed)
        {
            query = query.Where(page => page.TrashedAt == null);
        }

        if (TryDecodeCursor(cursor, out var afterSortKey, out var afterId))
        {
            query = query.Where(page =>
                page.SortKeyValue.CompareTo(afterSortKey) > 0
                || (page.SortKeyValue == afterSortKey && page.Id.CompareTo(afterId) > 0));
        }

        var rows = await query
            .OrderBy(page => page.SortKeyValue)
            .ThenBy(page => page.Id)
            .Take(boundedLimit + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > boundedLimit;
        var items = hasMore ? rows[..boundedLimit] : rows;
        var nextCursor = hasMore ? EncodeCursor(items[^1].SortKeyValue, items[^1].Id) : null;

        return new PageChildrenPage(items, nextCursor);
    }

    public async Task<RagPublicationManifestPage> GetPublicationManifestAsync(
        Guid workspaceId,
        string? spaceTag,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var boundedLimit = Math.Clamp(limit, 1, 200);

        // Array-containment predicates (text[] @> ARRAY['...']) — the same shape
        // FindAllByNormalizedTitleAsync's comment describes for other Postgres-
        // translated LINQ in this class. Deliberately no ToLower()/case-insensitive
        // fallback here: the tag convention is exact-match lowercase by design
        // (RagPublicationTags remarks).
        var query = db.Pages.AsNoTracking()
            .Where(page => page.WorkspaceId == workspaceId && page.TagsValue.Contains(RagPublicationTags.Publish));

        if (spaceTag is not null)
        {
            query = query.Where(page => page.TagsValue.Contains(spaceTag));
        }

        if (TryDecodeIdCursor(cursor, out var afterId))
        {
            query = query.Where(page => page.Id.CompareTo(afterId) > 0);
        }

        var rows = await query
            .OrderBy(page => page.Id)
            .Take(boundedLimit + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > boundedLimit;
        var items = hasMore ? rows[..boundedLimit] : rows;
        var nextCursor = hasMore ? EncodeIdCursor(items[^1].Id) : null;

        return new RagPublicationManifestPage(items, nextCursor);
    }

    public Task<bool> HasChildrenAsync(Guid pageId, CancellationToken cancellationToken) =>
        db.Pages.AsNoTracking().AnyAsync(page => page.ParentPageId == pageId && page.TrashedAt == null, cancellationToken);

    public async Task<IReadOnlyList<Page>> GetBreadcrumbAsync(Guid pageId, CancellationToken cancellationToken)
    {
        var chain = new List<Page>();
        Guid? currentId = pageId;
        var guard = 0;

        while (currentId is { } id && guard++ < 1000)
        {
            var page = await db.Pages.AsNoTracking().FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
            if (page is null)
            {
                break;
            }

            chain.Add(page);
            currentId = page.ParentPageId;
        }

        chain.Reverse();
        return chain;
    }

    public async Task<IReadOnlyList<Page>> FindAllByNormalizedTitleAsync(
        Guid workspaceId,
        string normalizedTitle,
        CancellationToken cancellationToken)
    {
        // This LINQ expression is translated to a server-side SQL LOWER() comparison by
        // EF Core/Npgsql — it never runs as client-side C# string.ToLower(), so the
        // analyzer's culture-sensitivity and StringComparison-overload suggestions do
        // not apply here (there is no client-side culture involved).
#pragma warning disable CA1304, CA1311, CA1862
        return await db.Pages.AsNoTracking()
            .Where(page => page.WorkspaceId == workspaceId
                && page.TrashedAt == null
                && page.TitleValue.ToLower() == normalizedTitle)
            .OrderBy(page => page.CreatedAt)
            .ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
    }

    public async Task<bool> IsSameOrDescendantAsync(Guid pageId, Guid candidateId, CancellationToken cancellationToken)
    {
        Guid? currentId = candidateId;
        var guard = 0;

        while (currentId is { } id && guard++ < 1000)
        {
            if (id == pageId)
            {
                return true;
            }

            currentId = await db.Pages.AsNoTracking()
                .Where(page => page.Id == id)
                .Select(page => page.ParentPageId)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return false;
    }

    public async Task<IReadOnlyList<Page>> GetSiblingsAsync(
        Guid workspaceId,
        Guid? parentPageId,
        bool includeTrashed,
        CancellationToken cancellationToken)
    {
        var query = db.Pages.AsNoTracking()
            .Where(page => page.WorkspaceId == workspaceId && page.ParentPageId == parentPageId);

        if (!includeTrashed)
        {
            query = query.Where(page => page.TrashedAt == null);
        }

        return await query
            .OrderBy(page => page.SortKeyValue)
            .ThenBy(page => page.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PageLink>> GetLinksForPageAsync(Guid sourcePageId, CancellationToken cancellationToken)
    {
        return await db.PageLinks.AsNoTracking()
            .Where(link => link.SourcePageId == sourcePageId)
            .OrderBy(link => link.OccurrenceIndex)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Page>> GetBacklinkSourcesAsync(Guid targetPageId, CancellationToken cancellationToken)
    {
        var sourceIds = await db.PageLinks.AsNoTracking()
            .Where(link => link.TargetPageId == targetPageId && link.ResolutionState == PageLinkResolutionState.Resolved)
            .Select(link => link.SourcePageId)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (sourceIds.Count == 0)
        {
            return [];
        }

        return await db.Pages.AsNoTracking()
            .Where(page => sourceIds.Contains(page.Id) && page.TrashedAt == null)
            .OrderBy(page => page.TitleValue)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PageRevision>> GetRevisionsAsync(Guid pageId, CancellationToken cancellationToken) =>
        await db.PageRevisions.AsNoTracking()
            .Where(revision => revision.PageId == pageId)
            .OrderByDescending(revision => revision.RevisionNumber)
            .ToListAsync(cancellationToken);

    public Task<PageRevision?> GetRevisionAsync(Guid pageId, long revisionNumber, CancellationToken cancellationToken) =>
        db.PageRevisions.AsNoTracking()
            .FirstOrDefaultAsync(revision => revision.PageId == pageId && revision.RevisionNumber == revisionNumber, cancellationToken);

    public async Task<int> PurgeEligibleTrashedPagesAsync(Guid workspaceId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var eligibleIds = await db.Pages.AsNoTracking()
            .Where(page => page.WorkspaceId == workspaceId && page.TrashedAt != null && page.PurgeAfter != null && page.PurgeAfter <= now)
            .Select(page => page.Id)
            .ToListAsync(cancellationToken);

        if (eligibleIds.Count == 0)
        {
            return 0;
        }

        // Cascading raw deletes in dependency order — drafts/links/revisions reference
        // pages but are never themselves the target of a foreign key, so no further
        // ordering concern beyond "children of pages before pages".
        await db.Drafts.Where(draft => draft.PageId != null && eligibleIds.Contains(draft.PageId!.Value))
            .ExecuteDeleteAsync(cancellationToken);
        await db.PageLinks.Where(link => eligibleIds.Contains(link.SourcePageId) || (link.TargetPageId != null && eligibleIds.Contains(link.TargetPageId.Value)))
            .ExecuteDeleteAsync(cancellationToken);
        await db.PageRevisions.Where(revision => eligibleIds.Contains(revision.PageId))
            .ExecuteDeleteAsync(cancellationToken);
        await db.Pages.Where(page => eligibleIds.Contains(page.Id))
            .ExecuteDeleteAsync(cancellationToken);

        return eligibleIds.Count;
    }

    public void Add(Page page) => db.Pages.Add(page);

    public void ReplaceLinks(Guid sourcePageId, IReadOnlyList<PageLink> links)
    {
        var existing = db.PageLinks.Where(link => link.SourcePageId == sourcePageId);
        db.PageLinks.RemoveRange(existing);
        db.PageLinks.AddRange(links);
    }

    public void AddRevision(PageRevision revision) => db.PageRevisions.Add(revision);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            db.ChangeTracker.Clear();
            var pageId = ex.Entries.Count > 0 && ex.Entries[0].Entity is Page page ? page.Id : Guid.Empty;
            throw new ConcurrencyConflictException(pageId);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: "ix_page_revisions_page_id_revision_number"
            })
        {
            // EF batches the immutable revision insert before the xmin-guarded page
            // update. Two truly simultaneous publishes can therefore collide on the
            // next revision number before PostgreSQL reports the expected xmin
            // concurrency failure. Both signals mean the submitted ETag lost the
            // race, so expose the same safe 412 response instead of leaking a 500.
            var pageId = db.ChangeTracker.Entries<Page>()
                .Select(entry => entry.Entity.Id)
                .FirstOrDefault();
            db.ChangeTracker.Clear();
            throw new ConcurrencyConflictException(pageId);
        }
    }

    // The RAG publication manifest sorts by Id alone (docs/32-rag-publication-
    // convention.md), unlike GetChildrenAsync's SortKey+Id cursor above — a separate,
    // narrower pair of helpers rather than overloading EncodeCursor/TryDecodeCursor
    // with an optional sort key.
    private static string EncodeIdCursor(Guid id) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(id.ToString("D", CultureInfo.InvariantCulture)));

    private static bool TryDecodeIdCursor(string? cursor, out Guid id)
    {
        id = Guid.Empty;

        if (string.IsNullOrEmpty(cursor))
        {
            return false;
        }

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            return Guid.TryParse(decoded, out id);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static string EncodeCursor(string sortKey, Guid id) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(sortKey + id.ToString("D", CultureInfo.InvariantCulture)));

    private static bool TryDecodeCursor(string? cursor, out string sortKey, out Guid id)
    {
        sortKey = string.Empty;
        id = Guid.Empty;

        if (string.IsNullOrEmpty(cursor))
        {
            return false;
        }

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            if (decoded.Length != SortKeyWidth + GuidWidth || !Guid.TryParse(decoded[SortKeyWidth..], out id))
            {
                id = Guid.Empty;
                return false;
            }

            sortKey = decoded[..SortKeyWidth];
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

using System.Globalization;
using System.Text;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Runbooks;
using ItWorx.KnowledgeHub.Domain.Runbooks;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Runbooks;

public sealed class RunbookRepository(KnowledgeHubDbContext db) : IRunbookRepository
{
    public Task<RunbookProfile?> FindAsync(Guid runbookId, CancellationToken cancellationToken) =>
        db.RunbookProfiles.FirstOrDefaultAsync(runbook => runbook.Id == runbookId, cancellationToken);

    public Task<RunbookProfile?> FindByPageIdAsync(Guid pageId, CancellationToken cancellationToken) =>
        db.RunbookProfiles.AsNoTracking().FirstOrDefaultAsync(runbook => runbook.PageId == pageId, cancellationToken);

    public async Task<string?> GetETagAsync(Guid runbookId, CancellationToken cancellationToken)
    {
        var xmin = await db.RunbookProfiles.AsNoTracking()
            .Where(runbook => runbook.Id == runbookId)
            .Select(runbook => (uint?)EF.Property<uint>(runbook, "xmin"))
            .FirstOrDefaultAsync(cancellationToken);

        return xmin?.ToString(CultureInfo.InvariantCulture);
    }

    public async Task<RunbookProfile?> FindForUpdateAsync(Guid runbookId, string expectedETag, CancellationToken cancellationToken)
    {
        if (!uint.TryParse(expectedETag, NumberStyles.None, CultureInfo.InvariantCulture, out var expectedXmin))
        {
            return null;
        }

        var runbook = await db.RunbookProfiles.FirstOrDefaultAsync(row => row.Id == runbookId, cancellationToken);
        if (runbook is null)
        {
            return null;
        }

        db.Entry(runbook).Property("xmin").OriginalValue = expectedXmin;
        return runbook;
    }

    public async Task<RunbookListPage> ListAsync(
        Guid workspaceId, string? riskLevel, string? status, string? cursor, int limit, CancellationToken cancellationToken)
    {
        var boundedLimit = Math.Clamp(limit, 1, 200);

        var query =
            from runbook in db.RunbookProfiles.AsNoTracking()
            join page in db.Pages.AsNoTracking() on runbook.PageId equals page.Id
            where page.WorkspaceId == workspaceId
            select runbook;

        if (!string.IsNullOrWhiteSpace(riskLevel) && Enum.TryParse<RunbookRiskLevel>(riskLevel, ignoreCase: true, out var parsedRisk))
        {
            query = query.Where(runbook => runbook.RiskLevel == parsedRisk);
        }

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<RunbookStatus>(status, ignoreCase: true, out var parsedStatus))
        {
            query = query.Where(runbook => runbook.Status == parsedStatus);
        }

        if (TryDecodeCursor(cursor, out var afterUpdatedAt, out var afterId))
        {
            query = query.Where(runbook =>
                runbook.UpdatedAt < afterUpdatedAt
                || (runbook.UpdatedAt == afterUpdatedAt && runbook.Id.CompareTo(afterId) < 0));
        }

        var rows = await query
            .OrderByDescending(runbook => runbook.UpdatedAt)
            .ThenByDescending(runbook => runbook.Id)
            .Take(boundedLimit + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > boundedLimit;
        var items = hasMore ? rows[..boundedLimit] : rows;
        var nextCursor = hasMore ? EncodeCursor(items[^1].UpdatedAt, items[^1].Id) : null;

        return new RunbookListPage(items, nextCursor);
    }

    public void Add(RunbookProfile runbook) => db.RunbookProfiles.Add(runbook);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            db.ChangeTracker.Clear();
            var runbookId = ex.Entries.Count > 0 && ex.Entries[0].Entity is RunbookProfile runbook ? runbook.Id : Guid.Empty;
            throw new ConcurrencyConflictException(runbookId);
        }
    }

    private static string EncodeCursor(DateTimeOffset updatedAt, Guid id) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(
            updatedAt.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) + ":" + id.ToString("D", CultureInfo.InvariantCulture)));

    private static bool TryDecodeCursor(string? cursor, out DateTimeOffset updatedAt, out Guid id)
    {
        updatedAt = default;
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

            updatedAt = DateTimeOffset.FromUnixTimeMilliseconds(unixMillis);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

using System.Globalization;
using System.Text;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Decisions;
using ItWorx.KnowledgeHub.Domain.Decisions;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Decisions;

public sealed class DecisionRepository(KnowledgeHubDbContext db) : IDecisionRepository
{
    public Task<DecisionRecord?> FindAsync(Guid decisionId, CancellationToken cancellationToken) =>
        db.DecisionRecords.FirstOrDefaultAsync(decision => decision.Id == decisionId, cancellationToken);

    public Task<DecisionRecord?> FindByPageIdAsync(Guid pageId, CancellationToken cancellationToken) =>
        db.DecisionRecords.AsNoTracking().FirstOrDefaultAsync(decision => decision.PageId == pageId, cancellationToken);

    public async Task<string?> GetETagAsync(Guid decisionId, CancellationToken cancellationToken)
    {
        var xmin = await db.DecisionRecords.AsNoTracking()
            .Where(decision => decision.Id == decisionId)
            .Select(decision => (uint?)EF.Property<uint>(decision, "xmin"))
            .FirstOrDefaultAsync(cancellationToken);

        return xmin?.ToString(CultureInfo.InvariantCulture);
    }

    public async Task<DecisionRecord?> FindForUpdateAsync(Guid decisionId, string expectedETag, CancellationToken cancellationToken)
    {
        if (!uint.TryParse(expectedETag, NumberStyles.None, CultureInfo.InvariantCulture, out var expectedXmin))
        {
            return null;
        }

        var decision = await db.DecisionRecords.FirstOrDefaultAsync(row => row.Id == decisionId, cancellationToken);
        if (decision is null)
        {
            return null;
        }

        db.Entry(decision).Property("xmin").OriginalValue = expectedXmin;
        return decision;
    }

    public async Task<int> GetNextDecisionNumberAsync(Guid workspaceId, Guid? projectId, CancellationToken cancellationToken)
    {
        var query = db.DecisionRecords.AsNoTracking().Where(decision => decision.WorkspaceId == workspaceId);
        query = projectId is { } id
            ? query.Where(decision => decision.ProjectId == id)
            : query.Where(decision => decision.ProjectId == null);

        var max = await query.Select(decision => (int?)decision.DecisionNumber).MaxAsync(cancellationToken);
        return (max ?? 0) + 1;
    }

    public async Task<DecisionListPage> ListAsync(
        Guid workspaceId, Guid? projectId, string? status, string? cursor, int limit, CancellationToken cancellationToken)
    {
        var boundedLimit = Math.Clamp(limit, 1, 200);
        var query = db.DecisionRecords.AsNoTracking().Where(decision => decision.WorkspaceId == workspaceId);

        if (projectId is { } id)
        {
            query = query.Where(decision => decision.ProjectId == id);
        }

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<DecisionStatus>(status, ignoreCase: true, out var parsedStatus))
        {
            query = query.Where(decision => decision.Status == parsedStatus);
        }

        if (TryDecodeCursor(cursor, out var afterUpdatedAt, out var afterId))
        {
            query = query.Where(decision =>
                decision.UpdatedAt < afterUpdatedAt
                || (decision.UpdatedAt == afterUpdatedAt && decision.Id.CompareTo(afterId) < 0));
        }

        var rows = await query
            .OrderByDescending(decision => decision.UpdatedAt)
            .ThenByDescending(decision => decision.Id)
            .Take(boundedLimit + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > boundedLimit;
        var items = hasMore ? rows[..boundedLimit] : rows;
        var nextCursor = hasMore ? EncodeCursor(items[^1].UpdatedAt, items[^1].Id) : null;

        return new DecisionListPage(items, nextCursor);
    }

    public void Add(DecisionRecord decision) => db.DecisionRecords.Add(decision);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            db.ChangeTracker.Clear();
            var decisionId = ex.Entries.Count > 0 && ex.Entries[0].Entity is DecisionRecord decision ? decision.Id : Guid.Empty;
            throw new ConcurrencyConflictException(decisionId);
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

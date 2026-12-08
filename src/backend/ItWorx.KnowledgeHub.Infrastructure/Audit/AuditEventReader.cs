using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Audit;

public sealed class AuditEventReader(KnowledgeHubDbContext db) : IAuditEventReader, IActivityEventReader
{
    private static readonly string[] OperationalTargets =
        ["page", "project", "decision", "runbook", "milestone", "project-update", "inventory-snapshot", "infrastructure-service"];

    public async Task<OperationalActivityPage> ListPageAsync(int limit, long? before, CancellationToken cancellationToken)
    {
        var size = Math.Clamp(limit, 1, 200);
        var query = db.AuditEvents.AsNoTracking();
        if (before is not null) query = query.Where(item => item.Id < before);
        var items = await query.OrderByDescending(item => item.Id).Take(size + 1)
            .Select(item => new AuditEventView(item.Id, item.ActorKind, item.ActorId, item.Source, item.Action,
                item.TargetType, item.TargetId, item.Summary, item.OccurredAt, item.CorrelationId)).ToListAsync(cancellationToken);
        return new OperationalActivityPage(items.Take(size).ToArray(), items.Count > size ? items[size - 1].Id : null);
    }

    public async Task<OperationalActivityPage> ListAsync(int limit, long? before, CancellationToken cancellationToken)
    {
        var size = Math.Clamp(limit, 1, 200);
        var query = db.AuditEvents.AsNoTracking().Where(item => OperationalTargets.Contains(item.TargetType));
        if (before is not null) query = query.Where(item => item.Id < before);
        var items = await query.OrderByDescending(item => item.Id).Take(size + 1)
            .Select(item => new AuditEventView(item.Id, item.ActorKind, item.ActorId, item.Source, item.Action,
                item.TargetType, item.TargetId, item.Summary, item.OccurredAt)).ToListAsync(cancellationToken);
        return new OperationalActivityPage(items.Take(size).ToArray(), items.Count > size ? items[size - 1].Id : null);
    }

    public async Task<IReadOnlyList<AuditEventView>> ListRecentAsync(int limit, CancellationToken cancellationToken) =>
        await db.AuditEvents
            .AsNoTracking()
            .OrderByDescending(item => item.OccurredAt)
            .ThenByDescending(item => item.Id)
            .Take(Math.Clamp(limit, 1, 200))
            .Select(item => new AuditEventView(
                item.Id, item.ActorKind, item.ActorId, item.Source, item.Action,
                item.TargetType, item.TargetId, item.Summary, item.OccurredAt))
            .ToListAsync(cancellationToken);
}

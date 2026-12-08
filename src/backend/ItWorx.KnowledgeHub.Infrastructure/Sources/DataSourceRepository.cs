using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Sources;
using ItWorx.KnowledgeHub.Domain.Sources;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ItWorx.KnowledgeHub.Infrastructure.Sources;

public sealed class DataSourceRepository(KnowledgeHubDbContext db) : IDataSourceRepository
{
    public async Task<IReadOnlyList<DataSource>> ListAsync(Guid workspaceId, Guid? afterId, int limit, CancellationToken cancellationToken) =>
        await db.Set<DataSource>().AsNoTracking().Where(source => source.WorkspaceId == workspaceId && (afterId == null || source.Id.CompareTo(afterId.Value) > 0))
            .OrderBy(source => source.Id).Take(Math.Clamp(limit, 1, 101)).ToListAsync(cancellationToken);
    public Task<DataSource?> FindAsync(Guid workspaceId, Guid id, CancellationToken cancellationToken) =>
        db.Set<DataSource>().SingleOrDefaultAsync(source => source.WorkspaceId == workspaceId && source.Id == id, cancellationToken);
    public Task<DataSource?> FindByKeyAsync(Guid workspaceId, string sourceKey, CancellationToken cancellationToken) =>
        db.Set<DataSource>().SingleOrDefaultAsync(source => source.WorkspaceId == workspaceId && source.SourceKey == sourceKey, cancellationToken);
    public void Add(DataSource source) => db.Set<DataSource>().Add(source);
    public async Task<bool> SaveAsync(AuditEventRecord? auditEvent, CancellationToken cancellationToken)
    {
        if (auditEvent is not null)
        {
            db.AuditEvents.Add(new AuditEventEntity
            {
                ActorKind = auditEvent.ActorKind.ToString(),
                ActorId = auditEvent.ActorId,
                Source = auditEvent.Source,
                Action = auditEvent.Action,
                TargetType = auditEvent.TargetType,
                TargetId = auditEvent.TargetId,
                Summary = auditEvent.Summary,
                CorrelationId = auditEvent.CorrelationId,
                OccurredAt = auditEvent.OccurredAt
            });
        }
        try { await db.SaveChangesAsync(cancellationToken); return true; }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return false; }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        { db.ChangeTracker.Clear(); return false; }
    }
}

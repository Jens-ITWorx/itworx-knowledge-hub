using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Audit;

public sealed class AuditEventRecorder(KnowledgeHubDbContext db) : IAuditEventRecorder
{
    public void Add(AuditEventRecord auditEvent) => db.AuditEvents.Add(ToEntity(auditEvent));

    public async Task RecordAsync(AuditEventRecord auditEvent, CancellationToken cancellationToken)
    {
        var entity = ToEntity(auditEvent);
        db.AuditEvents.Add(entity);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // ASP.NET Core Identity's own store methods (UserManager.UpdateAsync, and
            // therefore everything SignInManager calls internally) catch their own
            // DbUpdateConcurrencyException and return a failed IdentityResult instead of
            // throwing — but they do NOT clean up the resulting entity, which is left
            // tracked as "Modified" with a stale concurrency token. That silently rides
            // along in this request's DbContext until the next plain SaveChangesAsync
            // call (this one), which is where the exception actually surfaces, for an
            // entity this method never touched. Recording an audit event must never
            // fail the operation it is auditing, so: drop every other pending change,
            // keep only this audit insert, and retry once.
            db.ChangeTracker.Clear();
            db.AuditEvents.Add(entity);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static AuditEventEntity ToEntity(AuditEventRecord auditEvent) => new()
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
    };
}

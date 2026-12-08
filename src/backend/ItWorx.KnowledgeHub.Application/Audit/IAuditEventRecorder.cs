namespace ItWorx.KnowledgeHub.Application.Audit;

public interface IAuditEventRecorder
{
    /// <summary>Adds an audit event to the current unit of work without saving it.
    /// Callers that need one atomic commit with their domain mutation use this rather
    /// than <see cref="RecordAsync"/>.</summary>
    void Add(AuditEventRecord auditEvent);

    Task RecordAsync(AuditEventRecord auditEvent, CancellationToken cancellationToken);
}

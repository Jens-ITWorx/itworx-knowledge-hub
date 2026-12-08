namespace ItWorx.KnowledgeHub.Application.Audit;

public sealed record AuditEventView(
    long Id, string ActorKind, Guid? ActorId, string Source, string Action,
    string? TargetType, string? TargetId, string Summary, DateTimeOffset OccurredAt, string? CorrelationId = null);

public interface IAuditEventReader
{
    Task<IReadOnlyList<AuditEventView>> ListRecentAsync(int limit, CancellationToken cancellationToken);
    Task<OperationalActivityPage> ListPageAsync(int limit, long? before, CancellationToken cancellationToken);
}

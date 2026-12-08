namespace ItWorx.KnowledgeHub.Infrastructure.Persistence;

public sealed class AuditEventEntity
{
    public long Id { get; set; }

    public required string ActorKind { get; set; }

    public Guid? ActorId { get; set; }

    public required string Source { get; set; }

    public required string Action { get; set; }

    public string? TargetType { get; set; }

    public string? TargetId { get; set; }

    public required string Summary { get; set; }

    public string? CorrelationId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }
}

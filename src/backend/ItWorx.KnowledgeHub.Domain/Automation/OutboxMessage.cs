namespace ItWorx.KnowledgeHub.Domain.Automation;

/// <summary>
/// A transactional integration event (docs/07-domain-model.md "OutboxMessage",
/// docs/24-mcp-readiness.md "Outbox events"). Written in the same
/// <c>SaveChangesAsync</c> call as the aggregate mutation it describes, so the event
/// record and the mutation are atomically consistent — never "mutation committed but
/// event lost" or the reverse. No consumer/dispatcher exists yet in v1 ("The initial
/// outbox need not expose a public webhook"); this only guarantees the event is
/// durably and correctly recorded for a future one.
/// </summary>
public sealed class OutboxMessage
{
    private OutboxMessage(
        Guid id, string eventType, string aggregateType, string aggregateId, string payloadJson,
        DateTimeOffset createdAt, DateTimeOffset availableAt, DateTimeOffset? processedAt, int attempts, string? lastError)
    {
        Id = id;
        EventType = eventType;
        AggregateType = aggregateType;
        AggregateId = aggregateId;
        PayloadJson = payloadJson;
        CreatedAt = createdAt;
        AvailableAt = availableAt;
        ProcessedAt = processedAt;
        Attempts = attempts;
        LastError = lastError;
    }

    public Guid Id { get; }

    /// <summary>Stable, versioned event name, e.g. <c>page.created.v1</c>
    /// (docs/24-mcp-readiness.md).</summary>
    public string EventType { get; }

    public string AggregateType { get; }

    public string AggregateId { get; }

    /// <summary>Safe JSON payload — never secrets, passwords or raw attachment bytes
    /// (docs/07-domain-model.md "AuditEvent" applies the same exclusion; the same
    /// discipline is followed here).</summary>
    public string PayloadJson { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset AvailableAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public int Attempts { get; private set; }

    public string? LastError { get; private set; }

    public bool IsProcessed => ProcessedAt is not null;

    public static OutboxMessage Create(string eventType, string aggregateType, string aggregateId, string payloadJson, DateTimeOffset now) =>
        new(Guid.NewGuid(), eventType, aggregateType, aggregateId, payloadJson, now, now, processedAt: null, attempts: 0, lastError: null);

    public void MarkProcessed(DateTimeOffset now)
    {
        ProcessedAt = now;
    }

    public void MarkFailed(string error, TimeSpan retryDelay, DateTimeOffset now)
    {
        Attempts += 1;
        LastError = error;
        AvailableAt = now.Add(retryDelay);
    }
}

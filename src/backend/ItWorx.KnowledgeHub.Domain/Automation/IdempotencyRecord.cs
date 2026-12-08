namespace ItWorx.KnowledgeHub.Domain.Automation;

/// <summary>
/// A cached response for one <c>Idempotency-Key</c> retry
/// (docs/09-api-contract.md: "Idempotency-Key for retryable create/append
/// endpoints"). Scoped per caller (a service account or a signed-in user) plus the
/// literal key value the caller supplied — a retried request with the same key from
/// the same caller replays the original response instead of re-executing the
/// mutation.
/// </summary>
public sealed class IdempotencyRecord
{
    private IdempotencyRecord(
        Guid id, Guid callerId, string key, string requestFingerprint, int responseStatusCode,
        string responseBodyJson, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        Id = id;
        CallerId = callerId;
        Key = key;
        RequestFingerprint = requestFingerprint;
        ResponseStatusCode = responseStatusCode;
        ResponseBodyJson = responseBodyJson;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; }

    public Guid CallerId { get; }

    public string Key { get; }

    /// <summary>A hash of the request's method+path+body — if a caller reuses the
    /// same key with genuinely different request content, that is a real conflict,
    /// not a safe retry.</summary>
    public string RequestFingerprint { get; }

    public int ResponseStatusCode { get; }

    public string ResponseBodyJson { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset ExpiresAt { get; }

    public static IdempotencyRecord Create(
        Guid callerId, string key, string requestFingerprint, int responseStatusCode, string responseBodyJson,
        DateTimeOffset now, TimeSpan retention) =>
        new(Guid.NewGuid(), callerId, key, requestFingerprint, responseStatusCode, responseBodyJson, now, now.Add(retention));
}

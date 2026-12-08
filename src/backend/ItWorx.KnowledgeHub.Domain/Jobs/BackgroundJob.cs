using System.Text.Json;

namespace ItWorx.KnowledgeHub.Domain.Jobs;

/// <summary>A durable, workspace-scoped unit of operator work. Payload and result JSON
/// contain only bounded, non-secret product data; persisted failures are sanitized
/// summaries rather than exception messages.</summary>
public sealed class BackgroundJob
{
    public const int MaxStoredErrors = 20;
    public const int MaxErrorMessageLength = 280;

    private BackgroundJob() { }

    public Guid Id { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid ActorId { get; private set; }
    public BackgroundJobType Type { get; private set; }
    public BackgroundJobStatus Status { get; private set; }
    public string PayloadJson { get; private set; } = "{}";
    public string? ResultJson { get; private set; }
    public string ErrorsJson { get; private set; } = "[]";
    public string IdempotencyKeyHash { get; private set; } = string.Empty;
    public string PayloadHash { get; private set; } = string.Empty;
    public string? CorrelationId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset NextAttemptAt { get; private set; }
    public DateTimeOffset? CancelRequestedAt { get; private set; }
    public DateTimeOffset? LeaseUntil { get; private set; }
    public Guid? LeaseToken { get; private set; }
    public int AttemptCount { get; private set; }
    public int Total { get; private set; }
    public int Processed { get; private set; }
    public int Succeeded { get; private set; }
    public int Skipped { get; private set; }
    public int Failed { get; private set; }
    public long Version { get; private set; }

    public static BackgroundJob Create(
        Guid id,
        Guid workspaceId,
        Guid actorId,
        BackgroundJobType type,
        string payloadJson,
        string idempotencyKeyHash,
        string payloadHash,
        string? correlationId,
        DateTimeOffset now,
        int total)
    {
        if (id == Guid.Empty || workspaceId == Guid.Empty || actorId == Guid.Empty)
            throw new ArgumentException("Job identity fields must be non-empty.");
        ArgumentOutOfRangeException.ThrowIfNegative(total);
        if (payloadJson.Length > 2048 || idempotencyKeyHash.Length != 64 || payloadHash.Length != 64)
            throw new ArgumentException("Job payload and idempotency values must be bounded hashes.");

        return new BackgroundJob
        {
            Id = id,
            WorkspaceId = workspaceId,
            ActorId = actorId,
            Type = type,
            Status = BackgroundJobStatus.Queued,
            PayloadJson = payloadJson,
            IdempotencyKeyHash = idempotencyKeyHash,
            PayloadHash = payloadHash,
            CorrelationId = Limit(correlationId, 128),
            CreatedAt = now,
            NextAttemptAt = now,
            Total = total,
            Version = 1
        };
    }

    public bool IsTerminal => Status is BackgroundJobStatus.Succeeded
        or BackgroundJobStatus.PartiallySucceeded or BackgroundJobStatus.Failed or BackgroundJobStatus.Cancelled;

    public int Progress => Total == 0 ? (IsTerminal ? 100 : 0) : Math.Min(100, Processed * 100 / Total);

    public void Start(Guid leaseToken, DateTimeOffset now, DateTimeOffset leaseUntil)
    {
        if (IsTerminal)
            return;
        Status = BackgroundJobStatus.Running;
        StartedAt ??= now;
        LeaseToken = leaseToken;
        LeaseUntil = leaseUntil;
        AttemptCount++;
        Version++;
    }

    public void RenewLease(Guid leaseToken, DateTimeOffset leaseUntil)
    {
        if (Status == BackgroundJobStatus.Running && LeaseToken == leaseToken)
            LeaseUntil = leaseUntil;
    }

    public void RequestCancellation(DateTimeOffset now)
    {
        if (IsTerminal)
            return;
        CancelRequestedAt ??= now;
        if (Status == BackgroundJobStatus.Queued)
        {
            Status = BackgroundJobStatus.Cancelled;
            CompletedAt = now;
        }
        Version++;
    }

    public void RecordOutcome(BackgroundJobItemState state, string? code = null, string? message = null, Guid? itemId = null)
    {
        if (state is not (BackgroundJobItemState.Succeeded or BackgroundJobItemState.Skipped or BackgroundJobItemState.Failed))
            throw new ArgumentOutOfRangeException(nameof(state));
        if (Processed >= Total)
            throw new InvalidOperationException("A job cannot process more work items than its persisted total.");

        Processed++;
        switch (state)
        {
            case BackgroundJobItemState.Succeeded: Succeeded++; break;
            case BackgroundJobItemState.Skipped: Skipped++; break;
            case BackgroundJobItemState.Failed:
                Failed++;
                if (code is not null && message is not null)
                    AddError(code, message, itemId);
                break;
        }
        Version++;
    }

    public void Touch() => Version++;

    public void Complete(DateTimeOffset now, string? resultJson = null)
    {
        if (IsTerminal)
            return;
        ResultJson = resultJson is { Length: <= 4096 } ? resultJson : null;
        Status = Failed == 0 ? BackgroundJobStatus.Succeeded
            : Succeeded == 0 && Skipped == 0 ? BackgroundJobStatus.Failed
            : BackgroundJobStatus.PartiallySucceeded;
        CompletedAt = now;
        LeaseToken = null;
        LeaseUntil = null;
        Version++;
    }

    public void Cancel(DateTimeOffset now)
    {
        if (IsTerminal)
            return;
        Status = BackgroundJobStatus.Cancelled;
        CompletedAt = now;
        LeaseToken = null;
        LeaseUntil = null;
        Version++;
    }

    public void ScheduleRetry(DateTimeOffset now, DateTimeOffset retryAt, string code, string message)
    {
        if (IsTerminal)
            return;
        AddError(code, message, null);
        LeaseToken = null;
        LeaseUntil = null;
        if (AttemptCount <= 3 && CancelRequestedAt is null)
        {
            Status = BackgroundJobStatus.Queued;
            NextAttemptAt = retryAt;
        }
        else
        {
            if (Processed < Total)
                Processed++;
            Failed++;
            Status = Succeeded == 0 && Skipped == 0 ? BackgroundJobStatus.Failed : BackgroundJobStatus.PartiallySucceeded;
            CompletedAt = now;
        }
        Version++;
    }

    public void Fail(DateTimeOffset now, string code, string safeMessage)
    {
        if (IsTerminal)
            return;
        AddError(code, safeMessage, null);
        Failed++;
        Status = Succeeded == 0 && Skipped == 0 ? BackgroundJobStatus.Failed : BackgroundJobStatus.PartiallySucceeded;
        CompletedAt = now;
        LeaseToken = null;
        LeaseUntil = null;
        Version++;
    }

    public void SetResult(string resultJson)
    {
        ResultJson = resultJson.Length <= 4096 ? resultJson : null;
        Version++;
    }

    public void SetTotal(int total)
    {
        if (Status != BackgroundJobStatus.Queued || Processed != 0 || total < 0)
            throw new InvalidOperationException("The total can only be assigned before a queued job starts.");
        Total = total;
        Version++;
    }

    private void AddError(string code, string message, Guid? itemId)
    {
        try
        {
            var errors = JsonSerializer.Deserialize<List<BackgroundJobError>>(ErrorsJson) ?? [];
            if (errors.Count >= MaxStoredErrors)
                return;
            errors.Add(new BackgroundJobError(
                Limit(code, 64) ?? "job_error",
                Limit(message, MaxErrorMessageLength) ?? "De taak is mislukt.",
                itemId));
            ErrorsJson = JsonSerializer.Serialize(errors);
        }
        catch (JsonException)
        {
            ErrorsJson = "[]";
        }
    }

    private static string? Limit(string? value, int length) =>
        string.IsNullOrEmpty(value) ? value : value.Length <= length ? value : value[..length];
}

public sealed record BackgroundJobError(string Code, string Message, Guid? ItemId);

using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Domain.Jobs;

namespace ItWorx.KnowledgeHub.Application.Jobs;

/// <summary>Persistence and lease port for durable operator jobs. Implementations claim
/// with PostgreSQL SKIP LOCKED and keep the subtree snapshot in rows, never application
/// memory.</summary>
public interface IBackgroundJobRepository
{
    Task<EnqueueJobResult> EnqueueAsync(
        BackgroundJob job,
        Guid? rootPageId,
        string? tag,
        int maxCoursePages,
        BackgroundJobQueueLimits limits,
        AuditEventRecord auditEvent,
        CancellationToken cancellationToken);

    Task<BackgroundJob?> FindAsync(Guid workspaceId, Guid jobId, CancellationToken cancellationToken);
    Task<IReadOnlyList<BackgroundJob>> ListAsync(Guid workspaceId, int limit, CancellationToken cancellationToken);
    Task<BackgroundJob?> FindByIdempotencyAsync(Guid workspaceId, Guid actorId, string keyHash, CancellationToken cancellationToken);

    Task<bool> RequestCancellationAsync(
        Guid workspaceId,
        Guid jobId,
        DateTimeOffset now,
        AuditEventRecord auditEvent,
        CancellationToken cancellationToken);

    Task<Guid?> TryClaimNextAsync(Guid leaseToken, DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken cancellationToken);
    Task<bool> RenewLeaseAsync(Guid jobId, Guid leaseToken, DateTimeOffset leaseUntil, CancellationToken cancellationToken);
    Task<BackgroundJob?> FindLeasedAsync(Guid jobId, Guid leaseToken, CancellationToken cancellationToken);
    Task<BackgroundJobPageWorkItem?> FindNextPageItemAsync(Guid jobId, Guid leaseToken, CancellationToken cancellationToken);
    Task MarkPageItemProcessingAsync(Guid jobId, Guid leaseToken, long ordinal, DateTimeOffset now, CancellationToken cancellationToken);
    Task RecordPageItemOutcomeAsync(
        Guid jobId,
        Guid leaseToken,
        long ordinal,
        BackgroundJobItemState outcome,
        string? errorCode,
        string? errorMessage,
        Guid? pageId,
        DateTimeOffset now,
        CancellationToken cancellationToken);
    Task RecordJobOutcomeAsync(
        Guid jobId,
        Guid leaseToken,
        BackgroundJobItemState outcome,
        string? errorCode,
        string? errorMessage,
        CancellationToken cancellationToken);
    Task CompleteLeasedJobAsync(Guid jobId, Guid leaseToken, string? resultJson, DateTimeOffset now, CancellationToken cancellationToken);
    Task CancelLeasedJobAsync(Guid jobId, Guid leaseToken, DateTimeOffset now, CancellationToken cancellationToken);
    Task RetryLeasedJobAsync(Guid jobId, Guid leaseToken, DateTimeOffset now, DateTimeOffset retryAt, string code, string safeMessage, CancellationToken cancellationToken);
    Task FailLeasedJobAsync(Guid jobId, Guid leaseToken, DateTimeOffset now, string code, string safeMessage, CancellationToken cancellationToken);
    Task<bool> IsCancellationRequestedAsync(Guid jobId, Guid leaseToken, CancellationToken cancellationToken);
    Task<BackgroundJobQueueStatistics> GetQueueStatisticsAsync(CancellationToken cancellationToken);
}

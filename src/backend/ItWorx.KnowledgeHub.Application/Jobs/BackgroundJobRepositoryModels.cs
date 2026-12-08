using ItWorx.KnowledgeHub.Domain.Jobs;

namespace ItWorx.KnowledgeHub.Application.Jobs;

public enum EnqueueJobStatus
{
    Created,
    Existing,
    IdempotencyConflict,
    RootNotFound,
    TooManyPages,
    QueueFull
}

public sealed record EnqueueJobResult(EnqueueJobStatus Status, BackgroundJob? Job);

public sealed record BackgroundJobQueueLimits(int PendingPerWorkspace, int PendingPerActor, int CreatedPerDay);

public sealed record BackgroundJobPageWorkItem(
    long Ordinal,
    Guid PageId,
    bool InitiallyTagged,
    BackgroundJobItemState State);

public sealed record BackgroundJobQueueStatistics(long Queued, long Running, long Failed, DateTimeOffset? OldestQueuedAt);

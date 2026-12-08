namespace ItWorx.KnowledgeHub.Application.Operations;

public sealed record OperationalTelemetrySnapshot(
    long QueuedJobs, long RunningJobs, long FailedJobs,
    DateTimeOffset? OldestQueuedJobAt, DateTimeOffset? OldestPendingIngestionAt,
    DateTimeOffset? LatestInventoryCaptureAt, DateTimeOffset? LatestVerifiedBackupAt);

public interface IOperationalTelemetryReader
{
    Task<OperationalTelemetrySnapshot> ReadAsync(CancellationToken cancellationToken);
}

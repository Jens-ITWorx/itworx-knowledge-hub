namespace ItWorx.KnowledgeHub.Domain.Migration;

/// <summary>
/// One discovery-through-completion (or rollback) attempt at importing an external
/// source (docs/17-leafwiki-migration.md, docs/08-database-schema.md —
/// "import_jobs"). A unique source fingerprint plus invocation identity does not
/// itself prevent a new deliberate import; <see cref="IdempotencyKey"/> prevents an
/// accidental duplicate *execution* of the same accepted plan.
/// </summary>
public sealed class ImportJob
{
    private ImportJob(
        Guid id,
        Guid workspaceId,
        string adapterName,
        string sourceFingerprintSha256,
        string? planHash,
        ImportJobStatus status,
        string idempotencyKey,
        Guid actorId,
        DateTimeOffset createdAt,
        DateTimeOffset? startedAt,
        DateTimeOffset? completedAt,
        int discoveredCount,
        int plannedCount,
        int importedCount,
        int skippedCount,
        int failedCount)
    {
        Id = id;
        WorkspaceId = workspaceId;
        AdapterName = adapterName;
        SourceFingerprintSha256 = sourceFingerprintSha256;
        PlanHash = planHash;
        Status = status;
        IdempotencyKey = idempotencyKey;
        ActorId = actorId;
        CreatedAt = createdAt;
        StartedAt = startedAt;
        CompletedAt = completedAt;
        DiscoveredCount = discoveredCount;
        PlannedCount = plannedCount;
        ImportedCount = importedCount;
        SkippedCount = skippedCount;
        FailedCount = failedCount;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public string AdapterName { get; private set; }

    public string SourceFingerprintSha256 { get; private set; }

    public string? PlanHash { get; private set; }

    public ImportJobStatus Status { get; private set; }

    public string IdempotencyKey { get; private set; }

    public Guid ActorId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public int DiscoveredCount { get; private set; }

    public int PlannedCount { get; private set; }

    public int ImportedCount { get; private set; }

    public int SkippedCount { get; private set; }

    public int FailedCount { get; private set; }

    public static ImportJob CreateDiscovered(
        Guid workspaceId,
        string adapterName,
        string sourceFingerprintSha256,
        string idempotencyKey,
        Guid actorId,
        int discoveredCount,
        DateTimeOffset now)
    {
        return new ImportJob(
            Guid.NewGuid(),
            workspaceId,
            adapterName,
            sourceFingerprintSha256,
            planHash: null,
            ImportJobStatus.Discovered,
            idempotencyKey,
            actorId,
            now,
            startedAt: null,
            completedAt: null,
            discoveredCount,
            plannedCount: 0,
            importedCount: 0,
            skippedCount: 0,
            failedCount: 0);
    }

    public void MarkPlanReady(string planHash, int plannedCount)
    {
        if (Status != ImportJobStatus.Discovered)
        {
            throw new InvalidOperationException($"Cannot record a plan for a job in status {Status}.");
        }

        PlanHash = planHash;
        PlannedCount = plannedCount;
        Status = ImportJobStatus.PlanReady;
    }

    public void MarkExecuting(DateTimeOffset now)
    {
        if (Status != ImportJobStatus.PlanReady)
        {
            throw new InvalidOperationException($"Cannot execute a job in status {Status}; a plan must be ready first.");
        }

        Status = ImportJobStatus.Executing;
        StartedAt = now;
    }

    public void MarkCompleted(int importedCount, int skippedCount, int failedCount, DateTimeOffset now)
    {
        ImportedCount = importedCount;
        SkippedCount = skippedCount;
        FailedCount = failedCount;
        CompletedAt = now;
        // A validation mismatch or any failed item blocks completion
        // (docs/17-leafwiki-migration.md — "A validation mismatch blocks completion"):
        // the job is left in a diagnosable Failed state, never silently marked done.
        Status = failedCount > 0 ? ImportJobStatus.Failed : ImportJobStatus.Completed;
    }

    public void MarkRolledBack(DateTimeOffset now)
    {
        if (Status is not (ImportJobStatus.Completed or ImportJobStatus.Failed))
        {
            throw new InvalidOperationException($"Cannot roll back a job in status {Status}.");
        }

        Status = ImportJobStatus.RolledBack;
        CompletedAt = now;
    }
}

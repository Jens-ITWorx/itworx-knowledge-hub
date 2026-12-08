using System.Data;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Jobs;
using ItWorx.KnowledgeHub.Domain.Jobs;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ItWorx.KnowledgeHub.Infrastructure.Jobs;

public sealed class BackgroundJobRepository(
    KnowledgeHubDbContext db,
    IAuditEventRecorder auditEvents) : IBackgroundJobRepository
{
    public async Task<EnqueueJobResult> EnqueueAsync(
        BackgroundJob job,
        Guid? rootPageId,
        string? tag,
        int maxCoursePages,
        BackgroundJobQueueLimits limits,
        AuditEventRecord auditEvent,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        // Serialize quota checks with insertion across processes; a burst of
        // distinct idempotency keys must not race past the durable queue budget.
        var lockKey = "knowledge-hub:job-enqueue:" + job.WorkspaceId.ToString("N");
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({lockKey}))", cancellationToken);
        var prior = await FindByIdempotencyCoreAsync(job.WorkspaceId, job.ActorId, job.IdempotencyKeyHash, cancellationToken);
        if (prior is not null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new EnqueueJobResult(
                prior.PayloadHash == job.PayloadHash ? EnqueueJobStatus.Existing : EnqueueJobStatus.IdempotencyConflict,
                prior.PayloadHash == job.PayloadHash ? prior : null);
        }

        var pending = db.BackgroundJobs.Where(item => item.WorkspaceId == job.WorkspaceId
            && (item.Status == BackgroundJobStatus.Queued || item.Status == BackgroundJobStatus.Running));
        var since = job.CreatedAt.AddDays(-1);
        if (await pending.CountAsync(cancellationToken) >= limits.PendingPerWorkspace
            || await pending.CountAsync(item => item.ActorId == job.ActorId, cancellationToken) >= limits.PendingPerActor
            || await db.BackgroundJobs.CountAsync(item => item.WorkspaceId == job.WorkspaceId && item.CreatedAt >= since, cancellationToken) >= limits.CreatedPerDay)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new EnqueueJobResult(EnqueueJobStatus.QueueFull, null);
        }

        db.BackgroundJobs.Add(job);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsIdempotencyViolation(exception))
        {
            await transaction.RollbackAsync(cancellationToken);
            await transaction.DisposeAsync();
            db.ChangeTracker.Clear();
            prior = await FindByIdempotencyCoreAsync(job.WorkspaceId, job.ActorId, job.IdempotencyKeyHash, cancellationToken);
            return prior is not null && prior.PayloadHash == job.PayloadHash
                ? new EnqueueJobResult(EnqueueJobStatus.Existing, prior)
                : new EnqueueJobResult(EnqueueJobStatus.IdempotencyConflict, null);
        }

        if (job.Type == BackgroundJobType.CourseTagging)
        {
            if (rootPageId is null || string.IsNullOrWhiteSpace(tag))
                throw new InvalidOperationException("Course-tagging payload is incomplete.");

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                WITH RECURSIVE subtree(page_id) AS (
                    SELECT id FROM pages
                    WHERE id = {rootPageId.Value} AND workspace_id = {job.WorkspaceId} AND trashed_at IS NULL
                    UNION
                    SELECT child.id FROM pages child
                    INNER JOIN subtree parent ON child.parent_page_id = parent.page_id
                    WHERE child.workspace_id = {job.WorkspaceId} AND child.trashed_at IS NULL
                )
                INSERT INTO background_job_items (job_id, page_id, initially_tagged, state)
                SELECT {job.Id}, page.id,
                    EXISTS (SELECT 1 FROM unnest(page.tags) AS existing_tags(existing_tag) WHERE lower(existing_tags.existing_tag) = {tag}),
                    'Pending'
                FROM subtree
                INNER JOIN pages page ON page.id = subtree.page_id
                LIMIT {maxCoursePages + 1}
                """, cancellationToken);

            var itemCount = await db.BackgroundJobItems.CountAsync(item => item.JobId == job.Id, cancellationToken);
            if (itemCount == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return new EnqueueJobResult(EnqueueJobStatus.RootNotFound, null);
            }
            if (itemCount > maxCoursePages)
            {
                await transaction.RollbackAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return new EnqueueJobResult(EnqueueJobStatus.TooManyPages, null);
            }

            job.SetTotal(itemCount);
            await db.SaveChangesAsync(cancellationToken);
        }

        auditEvents.Add(auditEvent);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new EnqueueJobResult(EnqueueJobStatus.Created, job);
    }

    public Task<BackgroundJob?> FindAsync(Guid workspaceId, Guid jobId, CancellationToken cancellationToken) =>
        db.BackgroundJobs.AsNoTracking()
            .FirstOrDefaultAsync(job => job.WorkspaceId == workspaceId && job.Id == jobId, cancellationToken);

    public async Task<IReadOnlyList<BackgroundJob>> ListAsync(Guid workspaceId, int limit, CancellationToken cancellationToken) =>
        await db.BackgroundJobs.AsNoTracking()
            .Where(job => job.WorkspaceId == workspaceId)
            .OrderByDescending(job => job.CreatedAt)
            .ThenByDescending(job => job.Id)
            .Take(Math.Clamp(limit, 1, 100))
            .ToListAsync(cancellationToken);

    public Task<BackgroundJob?> FindByIdempotencyAsync(
        Guid workspaceId, Guid actorId, string keyHash, CancellationToken cancellationToken) =>
        FindByIdempotencyCoreAsync(workspaceId, actorId, keyHash, cancellationToken);

    public async Task<bool> RequestCancellationAsync(
        Guid workspaceId,
        Guid jobId,
        DateTimeOffset now,
        AuditEventRecord auditEvent,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Preserve cancellation intent even when a worker claims or renews the row
        // concurrently. A repeated request is a no-op, so it cannot emit duplicate
        // audit records or advance the snapshot version again.
        var updated = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE background_jobs
            SET cancel_requested_at = COALESCE(cancel_requested_at, {now}),
                completed_at = CASE WHEN status = 'Queued' THEN {now} ELSE completed_at END,
                status = CASE WHEN status = 'Queued' THEN 'Cancelled' ELSE status END,
                version = version + 1
            WHERE workspace_id = {workspaceId} AND id = {jobId}
              AND status IN ('Queued', 'Running') AND cancel_requested_at IS NULL
            """, cancellationToken);
        if (updated > 0)
        {
            await db.BackgroundJobItems.Where(item => item.JobId == jobId
                && db.BackgroundJobs.Any(job => job.Id == jobId && job.WorkspaceId == workspaceId && job.Status == BackgroundJobStatus.Cancelled))
                .ExecuteDeleteAsync(cancellationToken);
            auditEvents.Add(auditEvent);
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return updated > 0;
    }

    public async Task<Guid?> TryClaimNextAsync(
        Guid leaseToken,
        DateTimeOffset now,
        DateTimeOffset leaseUntil,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        var expired = await db.BackgroundJobs
            .Where(job => job.Status == BackgroundJobStatus.Running
                && job.LeaseUntil <= now
                && job.AttemptCount >= 4)
            .OrderBy(job => job.LeaseUntil)
            .Take(4)
            .ToListAsync(cancellationToken);
        foreach (var job in expired)
            job.ScheduleRetry(now, now, "worker_recovery_exhausted", "De taak kon na procesonderbrekingen niet worden hervat.");

        var cancelledQueued = await db.BackgroundJobs
            .Where(job => job.Status == BackgroundJobStatus.Queued && job.CancelRequestedAt != null)
            .OrderBy(job => job.CreatedAt)
            .Take(20)
            .ToListAsync(cancellationToken);
        foreach (var job in cancelledQueued)
            job.Cancel(now);

        if (expired.Count > 0 || cancelledQueued.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            var terminalIds = expired.Concat(cancelledQueued).Where(job => job.IsTerminal).Select(job => job.Id).ToArray();
            await db.BackgroundJobItems.Where(item => terminalIds.Contains(item.JobId)).ExecuteDeleteAsync(cancellationToken);
        }

        var candidate = await db.BackgroundJobs
            .FromSqlInterpolated($"""
                SELECT * FROM background_jobs
                WHERE (status = 'Queued' AND next_attempt_at <= {now})
                   OR (status = 'Running' AND lease_until <= {now} AND attempt_count < 4)
                ORDER BY created_at, id
                LIMIT 1
                FOR UPDATE SKIP LOCKED
                """)
            .FirstOrDefaultAsync(cancellationToken);

        if (candidate is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        candidate.Start(leaseToken, now, leaseUntil);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return candidate.Id;
    }

    public async Task<bool> RenewLeaseAsync(Guid jobId, Guid leaseToken, DateTimeOffset leaseUntil, CancellationToken cancellationToken)
    {
        return await db.BackgroundJobs.Where(item => item.Id == jobId && item.Status == BackgroundJobStatus.Running && item.LeaseToken == leaseToken)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.LeaseUntil, leaseUntil), cancellationToken) == 1;
    }

    public Task<BackgroundJob?> FindLeasedAsync(Guid jobId, Guid leaseToken, CancellationToken cancellationToken)
    {
        // Each mutation must use fresh cancellation and lease state rather than an
        // identity-resolved instance left in this long-lived worker scope.
        foreach (var entry in db.ChangeTracker.Entries<BackgroundJob>().Where(entry => entry.Entity.Id == jobId).ToArray())
            entry.State = EntityState.Detached;
        return db.BackgroundJobs.FirstOrDefaultAsync(
            job => job.Id == jobId && job.Status == BackgroundJobStatus.Running && job.LeaseToken == leaseToken,
            cancellationToken);
    }

    public async Task<BackgroundJobPageWorkItem?> FindNextPageItemAsync(Guid jobId, Guid leaseToken, CancellationToken cancellationToken)
    {
        if (!await HasLeaseAsync(jobId, leaseToken, cancellationToken))
            return null;
        return await db.BackgroundJobItems.AsNoTracking()
            .Where(item => item.JobId == jobId
                && (item.State == BackgroundJobItemState.Pending || item.State == BackgroundJobItemState.Processing))
            .OrderBy(item => item.Ordinal)
            .Select(item => new BackgroundJobPageWorkItem(item.Ordinal, item.PageId, item.InitiallyTagged, item.State))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task MarkPageItemProcessingAsync(
        Guid jobId, Guid leaseToken, long ordinal, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var job = await FindLeasedAsync(jobId, leaseToken, cancellationToken)
            ?? throw new InvalidOperationException("The job lease is no longer valid.");
        var item = await db.BackgroundJobItems.FirstAsync(
            row => row.JobId == jobId && row.Ordinal == ordinal, cancellationToken);
        item.MarkProcessing(now);
        job.Touch();
        await SaveWorkerChangesAsync(cancellationToken);
    }

    public async Task RecordPageItemOutcomeAsync(
        Guid jobId,
        Guid leaseToken,
        long ordinal,
        BackgroundJobItemState outcome,
        string? errorCode,
        string? errorMessage,
        Guid? pageId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var job = await FindLeasedAsync(jobId, leaseToken, cancellationToken)
            ?? throw new InvalidOperationException("The job lease is no longer valid.");
        var item = await db.BackgroundJobItems.FirstAsync(
            row => row.JobId == jobId && row.Ordinal == ordinal, cancellationToken);
        if (item.State is BackgroundJobItemState.Succeeded or BackgroundJobItemState.Skipped or BackgroundJobItemState.Failed)
            return;
        item.Complete(outcome, now);
        job.RecordOutcome(outcome, errorCode, errorMessage, pageId);
        await SaveWorkerChangesAsync(cancellationToken);
    }

    public async Task RecordJobOutcomeAsync(
        Guid jobId,
        Guid leaseToken,
        BackgroundJobItemState outcome,
        string? errorCode,
        string? errorMessage,
        CancellationToken cancellationToken)
    {
        var job = await FindLeasedAsync(jobId, leaseToken, cancellationToken)
            ?? throw new InvalidOperationException("The job lease is no longer valid.");
        job.RecordOutcome(outcome, errorCode, errorMessage);
        await SaveWorkerChangesAsync(cancellationToken);
    }

    public async Task CompleteLeasedJobAsync(
        Guid jobId, Guid leaseToken, string? resultJson, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var job = await FindLeasedAsync(jobId, leaseToken, cancellationToken)
            ?? throw new InvalidOperationException("The job lease is no longer valid.");
        job.Complete(now, resultJson);
        await SaveStateAsync(job, cancellationToken);
    }

    public async Task CancelLeasedJobAsync(Guid jobId, Guid leaseToken, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var job = await FindLeasedAsync(jobId, leaseToken, cancellationToken)
            ?? throw new InvalidOperationException("The job lease is no longer valid.");
        job.Cancel(now);
        await SaveStateAsync(job, cancellationToken);
    }

    public async Task RetryLeasedJobAsync(
        Guid jobId, Guid leaseToken, DateTimeOffset now, DateTimeOffset retryAt, string code, string safeMessage,
        CancellationToken cancellationToken)
    {
        var job = await FindLeasedAsync(jobId, leaseToken, cancellationToken)
            ?? throw new InvalidOperationException("The job lease is no longer valid.");
        job.ScheduleRetry(now, retryAt, code, safeMessage);
        await SaveStateAsync(job, cancellationToken);
    }

    public async Task FailLeasedJobAsync(
        Guid jobId, Guid leaseToken, DateTimeOffset now, string code, string safeMessage,
        CancellationToken cancellationToken)
    {
        var job = await FindLeasedAsync(jobId, leaseToken, cancellationToken)
            ?? throw new InvalidOperationException("The job lease is no longer valid.");
        job.Fail(now, code, safeMessage);
        await SaveStateAsync(job, cancellationToken);
    }

    private async Task SaveStateAsync(BackgroundJob job, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await SaveWorkerChangesAsync(cancellationToken);
        // Terminal jobs retain their counters, result, bounded errors and audit
        // history. Their potentially large recovery snapshot is no longer needed.
        if (job.IsTerminal)
            await db.BackgroundJobItems.Where(item => item.JobId == job.Id).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task SaveWorkerChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            var jobEntry = exception.Entries.FirstOrDefault(entry => entry.Entity is BackgroundJob);
            if (jobEntry?.Entity is not BackgroundJob job)
                throw;

            // Cancellation intentionally updates a running row with SQL so it cannot
            // be lost behind a tracked worker snapshot. If that update wins the race,
            // retry this worker save against the newer version while preserving the
            // cancellation columns (which this tracked instance never modified).
            var persisted = await db.BackgroundJobs.AsNoTracking()
                .Where(item => item.Id == job.Id)
                .Select(item => new { item.Version, item.Status, item.LeaseToken })
                .SingleOrDefaultAsync(cancellationToken);
            var version = jobEntry.Property(nameof(BackgroundJob.Version));
            if (persisted is null
                || persisted.Status != BackgroundJobStatus.Running
                || persisted.LeaseToken != job.LeaseToken
                || persisted.Version <= (long)version.OriginalValue!)
            {
                throw;
            }

            version.OriginalValue = persisted.Version;
            version.CurrentValue = checked(persisted.Version + 1);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task<bool> IsCancellationRequestedAsync(Guid jobId, Guid leaseToken, CancellationToken cancellationToken) =>
        await db.BackgroundJobs.AsNoTracking().AnyAsync(
            job => job.Id == jobId && job.Status == BackgroundJobStatus.Running
                && job.LeaseToken == leaseToken && job.CancelRequestedAt != null,
            cancellationToken);

    public async Task<BackgroundJobQueueStatistics> GetQueueStatisticsAsync(CancellationToken cancellationToken)
    {
        var queued = await db.BackgroundJobs.LongCountAsync(job => job.Status == BackgroundJobStatus.Queued, cancellationToken);
        var running = await db.BackgroundJobs.LongCountAsync(job => job.Status == BackgroundJobStatus.Running, cancellationToken);
        var failed = await db.BackgroundJobs.LongCountAsync(job => job.Status == BackgroundJobStatus.Failed, cancellationToken);
        var oldest = queued == 0
            ? null
            : await db.BackgroundJobs.Where(job => job.Status == BackgroundJobStatus.Queued)
                .MinAsync(job => (DateTimeOffset?)job.CreatedAt, cancellationToken);
        return new BackgroundJobQueueStatistics(queued, running, failed, oldest);
    }

    private Task<bool> HasLeaseAsync(Guid jobId, Guid leaseToken, CancellationToken cancellationToken) =>
        db.BackgroundJobs.AsNoTracking().AnyAsync(
            job => job.Id == jobId && job.Status == BackgroundJobStatus.Running && job.LeaseToken == leaseToken,
            cancellationToken);

    private Task<BackgroundJob?> FindByIdempotencyCoreAsync(
        Guid workspaceId, Guid actorId, string keyHash, CancellationToken cancellationToken) =>
        db.BackgroundJobs.AsNoTracking().FirstOrDefaultAsync(
            job => job.WorkspaceId == workspaceId && job.ActorId == actorId
                && job.IdempotencyKeyHash == keyHash,
            cancellationToken);

    private static bool IsIdempotencyViolation(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException!)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_background_jobs_idempotency" })
                return true;
            if (current.InnerException is null)
                break;
        }
        return false;
    }
}

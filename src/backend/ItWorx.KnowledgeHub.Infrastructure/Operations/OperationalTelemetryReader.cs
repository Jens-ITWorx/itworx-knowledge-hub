using ItWorx.KnowledgeHub.Application.Jobs;
using ItWorx.KnowledgeHub.Application.Operations;
using ItWorx.KnowledgeHub.Domain.Ingestion;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Operations;

public sealed class OperationalTelemetryReader(
    KnowledgeHubDbContext db, IBackgroundJobRepository jobs,
    IBackupService backups, IBackupEvidenceStore evidence) : IOperationalTelemetryReader
{
    public async Task<OperationalTelemetrySnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        var queue = await jobs.GetQueueStatisticsAsync(cancellationToken);
        var pending = db.IngestionProposals.AsNoTracking().Where(p =>
            p.Status != IngestionProposalStatus.Published && p.Status != IngestionProposalStatus.Rejected);
        var oldest = await db.IngestionProposalRevisions.AsNoTracking()
            .Where(r => pending.Any(p => p.Id == EF.Property<Guid>(r, "IngestionProposalId")))
            .Select(r => (DateTimeOffset?)r.OccurredAt).MinAsync(cancellationToken);
        var capture = await db.InventorySnapshots.AsNoTracking()
            .Select(s => (DateTimeOffset?)s.CapturedAt).MaxAsync(cancellationToken);
        var completed = await backups.ListBackupsAsync(cancellationToken);
        DateTimeOffset? verifiedBackup = null;
        if (completed.Count > 0 &&
            await evidence.GetAsync(completed[0].BackupId, cancellationToken) is { IntegrityVerifiedAt: not null })
            verifiedBackup = completed[0].CreatedAt;
        return new(queue.Queued, queue.Running, queue.Failed, queue.OldestQueuedAt,
            oldest, capture, verifiedBackup);
    }
}

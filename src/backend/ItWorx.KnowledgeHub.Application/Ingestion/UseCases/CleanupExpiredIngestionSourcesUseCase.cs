using ItWorx.KnowledgeHub.Application.Attachments;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Domain.Automation;

namespace ItWorx.KnowledgeHub.Application.Ingestion.UseCases;

public sealed record IngestionSourceRetentionCleanupResult(int SourceUsagesRemoved, int AttachmentReferencesRemoved);

/// <summary>Removes only stale, still proposal-owned source usages. The attachment
/// repository rechecks ownership immediately before staging each deletion, so a
/// concurrently published source is preserved. Proposal/source dossier metadata and
/// physical blobs are always retained.</summary>
public sealed class CleanupExpiredIngestionSourcesUseCase(
    IIngestionSourceRetentionRepository retention,
    IAttachmentRepository attachments,
    IAuditEventRecorder auditEvents,
    IngestionMetrics metrics,
    TimeProvider timeProvider)
{
    private const int BatchSize = 100;
    private static readonly TimeSpan RetentionDuration = TimeSpan.FromDays(30);

    public async Task<IngestionSourceRetentionCleanupResult> ExecuteAsync(CancellationToken cancellationToken)
    {
        try
        {
            var now = timeProvider.GetUtcNow();
            var candidates = await retention.FindExpiredProposalSourcesAsync(now - RetentionDuration, BatchSize, cancellationToken);
            if (candidates.Count == 0)
            {
                metrics.RecordRetentionNoop();
                return new IngestionSourceRetentionCleanupResult(0, 0);
            }

            var usagesRemoved = 0;
            var referencesRemoved = 0;
            foreach (var candidate in candidates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var cleanup = await attachments.RemoveExpiredProposalSourceUsageAsync(candidate, cancellationToken);
                if (!cleanup.UsageRemoved)
                    continue;

                usagesRemoved++;
                if (cleanup.ReferenceRemoved)
                    referencesRemoved++;

                auditEvents.Add(new AuditEventRecord(
                    AuditActorKind.System,
                    ActorId: null,
                    Source: "ingestion-retention",
                    Action: "ingestion-source.retained-reference-removed",
                    TargetType: "IngestionProposalSource",
                    TargetId: candidate.SourceId.ToString(),
                    Summary: "Expired proposal source reference removed.",
                    CorrelationId: null,
                    OccurredAt: now));
            }

            await retention.SaveChangesAsync(cancellationToken);
            metrics.RecordRetentionSuccess();
            return new IngestionSourceRetentionCleanupResult(usagesRemoved, referencesRemoved);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            metrics.RecordRetentionFailure();
            throw;
        }
    }
}

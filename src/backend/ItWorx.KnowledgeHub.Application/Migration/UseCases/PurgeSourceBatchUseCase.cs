using ItWorx.KnowledgeHub.Application.Attachments;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Contracts.Migration;

namespace ItWorx.KnowledgeHub.Application.Migration.UseCases;

public sealed record PurgeSourceBatchCommand(
    string BatchId,
    string Source,
    IReadOnlyList<SourceBatchPurgePageEvidence> Pages,
    string ConfirmationHash,
    Guid ActorId,
    string? CorrelationId);

public sealed record PurgeSourceBatchResult(
    bool Succeeded,
    bool StaleDryRun,
    SourceBatchPurgeInspection Inspection,
    int RemovedPages,
    int RemovedRevisions,
    int RemovedDrafts,
    int RemovedLinks,
    int RemovedAttachmentUsages,
    int RemovedAttachmentReferences,
    int RemovedImportJobs,
    int RemovedImportItems,
    int RemovedProvenanceRecords,
    int RemovedBlobs);

/// <summary>
/// Performs the one explicitly confirmed destructive source-batch cleanup. The
/// database transaction completes before physical blob deletion: a filesystem cleanup
/// failure can leave only a retriable orphan, never a retained page pointing to
/// missing bytes.
/// </summary>
public sealed class PurgeSourceBatchUseCase(
    ISourceBatchPurgeRepository purgeRepository,
    IAttachmentBlobStore blobs,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public Task<SourceBatchPurgeInspection> DryRunAsync(
        string batchId,
        string source,
        IReadOnlyList<SourceBatchPurgePageEvidence> pages,
        CancellationToken cancellationToken) =>
        purgeRepository.InspectAsync(new SourceBatchPurgeSelection(batchId, source, pages), cancellationToken);

    public async Task<PurgeSourceBatchResult> ExecuteAsync(PurgeSourceBatchCommand command, CancellationToken cancellationToken)
    {
        var selection = new SourceBatchPurgeSelection(command.BatchId, command.Source, command.Pages);
        var execution = await purgeRepository.PurgeAsync(selection, command.ConfirmationHash, cancellationToken);
        var inspection = execution.Inspection;

        if (!inspection.IsSafe)
        {
            return new PurgeSourceBatchResult(false, false, inspection, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        }

        if (!string.Equals(inspection.ConfirmationHash, command.ConfirmationHash, StringComparison.Ordinal))
        {
            return new PurgeSourceBatchResult(false, true, inspection, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        }

        var removedBlobs = 0;
        foreach (var sha256 in execution.BlobSha256sToDelete)
        {
            if (await blobs.DeleteVerifiedAsync(sha256, cancellationToken))
            {
                removedBlobs++;
            }
        }

        var now = timeProvider.GetUtcNow();
        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                command.ActorId,
                Source: "source-batch-purge",
                Action: "source-batch.purged",
                TargetType: "source_batch",
                TargetId: command.BatchId,
                Summary: $"Bronbatch {command.BatchId} ({command.Source}) definitief verwijderd: {execution.RemovedPages} pagina('s), {removedBlobs} blob(s).",
                command.CorrelationId,
                now),
            cancellationToken);

        return new PurgeSourceBatchResult(
            true, false, inspection, execution.RemovedPages, execution.RemovedRevisions,
            execution.RemovedDrafts, execution.RemovedLinks, execution.RemovedAttachmentUsages,
            execution.RemovedAttachmentReferences, execution.RemovedImportJobs,
            execution.RemovedImportItems, execution.RemovedProvenanceRecords, removedBlobs);
    }
}

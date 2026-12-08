namespace ItWorx.KnowledgeHub.Application.Migration;

using ItWorx.KnowledgeHub.Contracts.Migration;

/// <summary>
/// Narrow, administrator-initiated destructive cleanup for a source batch that was
/// published through the generic API instead of the import-job pipeline. The caller
/// must provide independently recorded target identifiers; this port never discovers
/// targets from a title or a tree path alone.
/// </summary>
public interface ISourceBatchPurgeRepository
{
    Task<SourceBatchPurgeInspection> InspectAsync(SourceBatchPurgeSelection selection, CancellationToken cancellationToken);

    Task<SourceBatchPurgeExecution> PurgeAsync(
        SourceBatchPurgeSelection selection,
        string expectedConfirmationHash,
        CancellationToken cancellationToken);
}

public sealed record SourceBatchPurgeSelection(
    string BatchId,
    string Source,
    IReadOnlyList<SourceBatchPurgePageEvidence> Pages);

public sealed record SourceBatchPurgeInspection(
    bool IsSafe,
    string ConfirmationHash,
    int PageCount,
    int DescendantPageCount,
    int RevisionCount,
    int DraftCount,
    int LinkCount,
    int AttachmentUsageCount,
    int AttachmentReferenceCount,
    int OrphanedBlobCount,
    int SharedBlobCount,
    int ImportJobCount,
    int ImportItemCount,
    int ProvenanceCount,
    int SourceTagAssignmentCount,
    int SearchIndexRecordCount,
    int GeneratedSourceDerivedPageCount,
    int RetainedPageCount,
    IReadOnlyList<string> Blockers);

public sealed record SourceBatchPurgeExecution(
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
    IReadOnlyList<string> BlobSha256sToDelete);

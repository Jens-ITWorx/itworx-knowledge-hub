namespace ItWorx.KnowledgeHub.Contracts.Migration;

/// <summary>
/// A stable page identifier paired with the already reviewed content hash from the
/// source-batch ledger. A tag alone is not sufficient provenance for a hard purge.
/// </summary>
public sealed record SourceBatchPurgePageEvidence(Guid PageId, string ContentHash);

public sealed record SourceBatchPurgeRequest(
    string BatchId,
    string Source,
    IReadOnlyList<SourceBatchPurgePageEvidence> Pages);

public sealed record ExecuteSourceBatchPurgeRequest(
    string BatchId,
    string Source,
    IReadOnlyList<SourceBatchPurgePageEvidence> Pages,
    string ConfirmationHash);

public sealed record SourceBatchPurgeDryRunResponse(
    bool Safe,
    string ConfirmationHash,
    int Pages,
    int DescendantPages,
    int Revisions,
    int Drafts,
    int Links,
    int AttachmentUsages,
    int AttachmentReferences,
    int OrphanedBlobs,
    int SharedBlobs,
    int ImportJobs,
    int ImportItems,
    int ProvenanceRecords,
    int SourceTagAssignments,
    int SearchIndexRecords,
    int GeneratedSourceDerivedPages,
    int RetainedPages,
    IReadOnlyList<string> Blockers);

public sealed record SourceBatchPurgeResponse(
    string Status,
    SourceBatchPurgeDryRunResponse DryRun,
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

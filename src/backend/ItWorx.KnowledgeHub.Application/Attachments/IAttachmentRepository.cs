using ItWorx.KnowledgeHub.Application.Ingestion;
using ItWorx.KnowledgeHub.Domain.Attachments;

namespace ItWorx.KnowledgeHub.Application.Attachments;

/// <summary>Result of orphan-removal for one staging session's attachment usages
/// (see <see cref="IAttachmentRepository.RemoveOrphanedStagingAttachmentsAsync"/>).
/// <see cref="CandidateBlobHashes"/> are the content hashes of every
/// <see cref="AttachmentReference"/> row removed by that call — each is a *candidate*
/// for physical blob garbage collection only, not yet confirmed unreferenced
/// workspace-wide (a second, possibly identical, upload elsewhere may still hold a
/// live reference to the same hash) — see <c>OrphanedBlobGarbageCollector</c>.</summary>
public sealed record StagingAttachmentCleanupResult(int ReferencesRemoved, IReadOnlyList<string> CandidateBlobHashes)
{
    public static readonly StagingAttachmentCleanupResult None = new(0, []);
}

public sealed record ProposalSourceAttachmentCleanupResult(bool UsageRemoved, bool ReferenceRemoved)
{
    public static readonly ProposalSourceAttachmentCleanupResult None = new(false, false);
}

public interface IAttachmentRepository
{
    Task<AttachmentBlob?> FindBlobAsync(string sha256, CancellationToken cancellationToken);

    void AddBlob(AttachmentBlob blob);

    Task<AttachmentReference?> FindReferenceAsync(Guid referenceId, CancellationToken cancellationToken);

    void AddReference(AttachmentReference reference);

    void AddUsage(AttachmentUsage usage);

    /// <summary>Project-owned icon usages, tracked so icon rotation can retire prior
    /// references in the same unit of work as the project pointer change.</summary>
    Task<IReadOnlyList<AttachmentUsage>> GetUsagesForProjectAsync(Guid projectId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AttachmentUsage>>([]);

    Task<bool> HasOtherUsagesAsync(Guid attachmentReferenceId, Guid excludingUsageId, CancellationToken cancellationToken) =>
        Task.FromResult(false);

    void RemoveUsage(AttachmentUsage usage) => throw new NotSupportedException();

    void RemoveReference(AttachmentReference reference) => throw new NotSupportedException();

    Task<IReadOnlyList<AttachmentReference>> GetReferencesForPageAsync(Guid pageId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<string, AttachmentBlob>> FindBlobsAsync(IReadOnlyCollection<string> sha256Hashes, CancellationToken cancellationToken);

    /// <summary>The single owning usage row for a logical reference (page/staging-session
    /// ownership is always exactly one row per reference — see <see cref="AttachmentUsage"/>).
    /// Used by <c>GetAttachmentContentUseCase</c> to decide whether a staged (not yet
    /// published) attachment's stricter authorization applies. <c>null</c> for an
    /// orphaned reference with no usage at all (never served).</summary>
    Task<AttachmentUsage?> FindUsageForReferenceAsync(Guid attachmentReferenceId, CancellationToken cancellationToken);

    /// <summary>Of the given candidate content hashes, the subset with zero remaining
    /// <see cref="AttachmentReference"/> rows anywhere in the system — safe to physically
    /// garbage-collect. Always re-check immediately before deleting (never cache), and
    /// always under <c>AttachmentContentLock</c> for the hash, to close the
    /// concurrent-upload-of-identical-content race.</summary>
    Task<IReadOnlyList<string>> FindUnreferencedBlobHashesAsync(IReadOnlyCollection<string> candidateHashes, CancellationToken cancellationToken);

    /// <summary>Removes the given <see cref="AttachmentBlob"/> rows. The caller is
    /// responsible for having already confirmed (under lock) that no reference remains
    /// and for the corresponding physical-file deletion.</summary>
    Task<int> RemoveBlobRecordsAsync(IReadOnlyCollection<string> sha256Hashes, CancellationToken cancellationToken);

    /// <summary>Every usage still owned by an open page-creation session, *tracked*
    /// (not <c>AsNoTracking</c>) so <c>CommitPageCreationSessionUseCase</c> can call
    /// <see cref="AttachmentUsage.AttachToPage"/> on each and have the resulting
    /// UPDATEs ride the same <c>SaveChangesAsync</c> transaction as the new page's own
    /// INSERT — the atomicity guarantee at the center of the staged-creation design
    /// (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md).</summary>
    Task<IReadOnlyList<AttachmentUsage>> GetUsagesForStagingSessionAsync(Guid stagingSessionId, CancellationToken cancellationToken);

    /// <summary>Stages the ownership transfer of every source belonging to a published
    /// proposal. The caller's aggregate save commits these tracked changes atomically
    /// with the page, revision, proposal, audit record and outbox event.</summary>
    Task TransferProposalUsagesToPageAsync(Guid ingestionProposalId, Guid pageId, CancellationToken cancellationToken);

    /// <summary>Stages deletion of one stale, still unpublished proposal-owned usage.
    /// The repository rechecks every ownership predicate at execution time and removes
    /// its reference only if no other usage remains. It never removes physical blobs.</summary>
    Task<ProposalSourceAttachmentCleanupResult> RemoveExpiredProposalSourceUsageAsync(
        IngestionSourceRetentionCandidate source,
        CancellationToken cancellationToken) => Task.FromResult(ProposalSourceAttachmentCleanupResult.None);

    /// <summary>Compensation for a discarded (or expired) staging session: removes
    /// every usage still pointing at it, then removes any attachment reference left
    /// with no remaining usage at all — the same two-step orphan-removal shape as
    /// <c>IPageRollbackRepository.RemoveOrphanedImportedAttachmentsAsync</c>. Executes
    /// immediately (bulk <c>ExecuteDeleteAsync</c>), independent of the caller's own
    /// <see cref="SaveChangesAsync"/> — deliberately not required to be atomic with
    /// marking the session discarded (an orphaned-but-undiscarded session is safely
    /// retryable and never a data-loss risk; the physical blob is never touched here,
    /// matching <c>AttachmentUsage</c>'s "orphan cleanup follows retention
    /// separately" — see <c>OrphanedBlobGarbageCollector</c> for the actual physical
    /// cleanup, driven by the returned <see cref="StagingAttachmentCleanupResult.CandidateBlobHashes"/>).
    /// </summary>
    Task<StagingAttachmentCleanupResult> RemoveOrphanedStagingAttachmentsAsync(Guid stagingSessionId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

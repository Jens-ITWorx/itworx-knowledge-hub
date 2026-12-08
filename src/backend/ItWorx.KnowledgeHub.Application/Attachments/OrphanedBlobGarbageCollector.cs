namespace ItWorx.KnowledgeHub.Application.Attachments;

/// <summary>
/// Safe, lock-serialized physical deletion of attachment blobs that have become
/// unreferenced — used by both the explicit "discard a staging session" flow
/// (<c>DiscardPageCreationSessionUseCase</c>) and the automatic expired-session cleanup
/// worker (<c>CleanupExpiredPageCreationSessionsUseCase</c>). Never touches a blob that
/// might still be shared by another, unrelated <c>AttachmentReference</c> — the whole
/// point of content-addressed deduplication is that one physical file can back many
/// logical references, so "this session's staged reference is gone" is only ever a
/// *candidate* for deletion, re-verified here under <see cref="AttachmentContentLock"/>
/// immediately before acting.
/// </summary>
public sealed class OrphanedBlobGarbageCollector(
    IAttachmentRepository attachments, IAttachmentBlobStore blobStore, AttachmentContentLock contentLock)
{
    /// <summary>Returns the number of blobs actually physically removed. A blob whose
    /// file was already missing on disk still has its now-pointless database row
    /// removed (treated as removed for reporting purposes) — never left dangling
    /// forever just because an earlier partial run already deleted the bytes.</summary>
    public async Task<int> CollectAsync(IReadOnlyCollection<string> candidateHashes, CancellationToken cancellationToken)
    {
        if (candidateHashes.Count == 0)
        {
            return 0;
        }

        var removed = 0;
        foreach (var hash in candidateHashes.Distinct(StringComparer.Ordinal))
        {
            using var lease = await contentLock.AcquireAsync(hash, cancellationToken);

            // Re-check under the lock: the candidate list was computed before this lock
            // was acquired, and a concurrent upload of the exact same bytes may have
            // created a brand-new live reference to this hash in the meantime.
            var stillUnreferenced = await attachments.FindUnreferencedBlobHashesAsync([hash], cancellationToken);
            if (stillUnreferenced.Count == 0)
            {
                continue;
            }

            // Database truth first (matches the established PurgeSourceBatchUseCase
            // ordering): if the process crashes between these two calls, the worst case
            // is an orphaned file on disk with no database row pointing at it — safe,
            // recoverable by a future disk-level sweep, never a database row pointing at
            // bytes that no longer exist.
            await attachments.RemoveBlobRecordsAsync([hash], cancellationToken);

            // Tolerates an already-missing file (a previous run's crash-after-DB-delete,
            // or the file was never actually written) — DeleteVerifiedAsync returns
            // false rather than throwing.
            await blobStore.DeleteVerifiedAsync(hash, cancellationToken);
            removed++;
        }

        return removed;
    }
}

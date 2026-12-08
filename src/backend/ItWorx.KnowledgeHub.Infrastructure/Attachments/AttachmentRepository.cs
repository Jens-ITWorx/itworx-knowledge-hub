using ItWorx.KnowledgeHub.Application.Attachments;
using ItWorx.KnowledgeHub.Application.Ingestion;
using ItWorx.KnowledgeHub.Domain.Attachments;
using ItWorx.KnowledgeHub.Domain.Ingestion;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Attachments;

public sealed class AttachmentRepository(KnowledgeHubDbContext db) : IAttachmentRepository
{
    public Task<AttachmentBlob?> FindBlobAsync(string sha256, CancellationToken cancellationToken)
    {
        var normalized = sha256.ToLowerInvariant();
        return db.AttachmentBlobs.FirstOrDefaultAsync(blob => blob.Sha256 == normalized, cancellationToken);
    }

    public void AddBlob(AttachmentBlob blob) => db.AttachmentBlobs.Add(blob);

    public Task<AttachmentReference?> FindReferenceAsync(Guid referenceId, CancellationToken cancellationToken) =>
        db.AttachmentReferences.FirstOrDefaultAsync(reference => reference.Id == referenceId, cancellationToken);

    public void AddReference(AttachmentReference reference) => db.AttachmentReferences.Add(reference);

    public void AddUsage(AttachmentUsage usage) => db.AttachmentUsages.Add(usage);

    public async Task<IReadOnlyList<AttachmentUsage>> GetUsagesForProjectAsync(Guid projectId, CancellationToken cancellationToken) =>
        await db.AttachmentUsages.Where(usage => usage.ProjectId == projectId)
            .OrderBy(usage => usage.CreatedAt).ToListAsync(cancellationToken);

    public Task<bool> HasOtherUsagesAsync(Guid attachmentReferenceId, Guid excludingUsageId, CancellationToken cancellationToken) =>
        db.AttachmentUsages.AsNoTracking().AnyAsync(
            usage => usage.AttachmentReferenceId == attachmentReferenceId && usage.Id != excludingUsageId,
            cancellationToken);

    public void RemoveUsage(AttachmentUsage usage) => db.AttachmentUsages.Remove(usage);

    public void RemoveReference(AttachmentReference reference) => db.AttachmentReferences.Remove(reference);

    public async Task<IReadOnlyList<AttachmentReference>> GetReferencesForPageAsync(Guid pageId, CancellationToken cancellationToken)
    {
        var referenceIds = await db.AttachmentUsages.AsNoTracking()
            .Where(usage => usage.PageId == pageId)
            .Select(usage => usage.AttachmentReferenceId)
            .ToListAsync(cancellationToken);

        return await db.AttachmentReferences.AsNoTracking()
            .Where(reference => referenceIds.Contains(reference.Id) && reference.TrashedAt == null)
            .OrderBy(reference => reference.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, AttachmentBlob>> FindBlobsAsync(
        IReadOnlyCollection<string> sha256Hashes, CancellationToken cancellationToken)
    {
        if (sha256Hashes.Count == 0)
        {
            return new Dictionary<string, AttachmentBlob>(StringComparer.Ordinal);
        }

        var blobs = await db.AttachmentBlobs.AsNoTracking()
            .Where(blob => sha256Hashes.Contains(blob.Sha256))
            .ToListAsync(cancellationToken);

        return blobs.ToDictionary(blob => blob.Sha256, StringComparer.Ordinal);
    }

    public async Task<IReadOnlyList<AttachmentUsage>> GetUsagesForStagingSessionAsync(
        Guid stagingSessionId, CancellationToken cancellationToken) =>
        await db.AttachmentUsages
            .Where(usage => usage.StagingSessionId == stagingSessionId)
            .ToListAsync(cancellationToken);

    public async Task TransferProposalUsagesToPageAsync(Guid ingestionProposalId, Guid pageId, CancellationToken cancellationToken)
    {
        var usages = await db.AttachmentUsages
            .Where(usage => usage.IngestionProposalId == ingestionProposalId)
            .ToListAsync(cancellationToken);
        foreach (var usage in usages)
        {
            usage.TransferProposalToPage(pageId);
        }
    }

    public async Task<ProposalSourceAttachmentCleanupResult> RemoveExpiredProposalSourceUsageAsync(
        IngestionSourceRetentionCandidate source,
        CancellationToken cancellationToken)
    {
        var sourceUsage = await (
            from usage in db.AttachmentUsages
            join proposal in db.IngestionProposals on usage.IngestionProposalId equals proposal.Id
            join proposalSource in db.Set<IngestionProposalSource>()
                on usage.IngestionProposalId equals EF.Property<Guid>(proposalSource, "IngestionProposalId")
            where proposal.Id == source.ProposalId
                && proposal.Status != IngestionProposalStatus.Published
                && proposalSource.Id == source.SourceId
                && proposalSource.AttachmentReferenceId == source.AttachmentReferenceId
                && usage.AttachmentReferenceId == source.AttachmentReferenceId
                && usage.IngestionProposalId == source.ProposalId
            select usage).SingleOrDefaultAsync(cancellationToken);

        if (sourceUsage is null)
            return ProposalSourceAttachmentCleanupResult.None;

        var hasOtherUsage = await db.AttachmentUsages.AsNoTracking()
            .AnyAsync(item => item.AttachmentReferenceId == source.AttachmentReferenceId && item.Id != sourceUsage.Id, cancellationToken);
        db.AttachmentUsages.Remove(sourceUsage);
        if (hasOtherUsage)
            return new ProposalSourceAttachmentCleanupResult(true, false);

        var reference = await db.AttachmentReferences
            .SingleOrDefaultAsync(item => item.Id == source.AttachmentReferenceId, cancellationToken);
        if (reference is not null)
            db.AttachmentReferences.Remove(reference);

        return new ProposalSourceAttachmentCleanupResult(true, reference is not null);
    }

    public Task<AttachmentUsage?> FindUsageForReferenceAsync(Guid attachmentReferenceId, CancellationToken cancellationToken) =>
        db.AttachmentUsages.AsNoTracking()
            .Where(usage => usage.AttachmentReferenceId == attachmentReferenceId)
            .OrderBy(usage => usage.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> FindUnreferencedBlobHashesAsync(
        IReadOnlyCollection<string> candidateHashes, CancellationToken cancellationToken)
    {
        if (candidateHashes.Count == 0)
        {
            return [];
        }

        var normalized = candidateHashes.Select(hash => hash.ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToList();
        var stillReferenced = await db.AttachmentReferences.AsNoTracking()
            .Where(reference => normalized.Contains(reference.BlobSha256))
            .Select(reference => reference.BlobSha256)
            .Distinct()
            .ToListAsync(cancellationToken);

        return normalized.Except(stillReferenced, StringComparer.Ordinal).ToList();
    }

    public async Task<int> RemoveBlobRecordsAsync(IReadOnlyCollection<string> sha256Hashes, CancellationToken cancellationToken)
    {
        if (sha256Hashes.Count == 0)
        {
            return 0;
        }

        return await db.AttachmentBlobs.Where(blob => sha256Hashes.Contains(blob.Sha256)).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<StagingAttachmentCleanupResult> RemoveOrphanedStagingAttachmentsAsync(
        Guid stagingSessionId, CancellationToken cancellationToken)
    {
        var referenceIds = await db.AttachmentUsages.AsNoTracking()
            .Where(usage => usage.StagingSessionId == stagingSessionId)
            .Select(usage => usage.AttachmentReferenceId)
            .ToListAsync(cancellationToken);

        if (referenceIds.Count == 0)
        {
            return StagingAttachmentCleanupResult.None;
        }

        await db.AttachmentUsages.Where(usage => usage.StagingSessionId == stagingSessionId)
            .ExecuteDeleteAsync(cancellationToken);

        var stillUsedIds = await db.AttachmentUsages.AsNoTracking()
            .Where(usage => referenceIds.Contains(usage.AttachmentReferenceId))
            .Select(usage => usage.AttachmentReferenceId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var orphanedIds = referenceIds.Except(stillUsedIds).ToList();
        if (orphanedIds.Count == 0)
        {
            return StagingAttachmentCleanupResult.None;
        }

        var candidateBlobHashes = await db.AttachmentReferences.AsNoTracking()
            .Where(reference => orphanedIds.Contains(reference.Id))
            .Select(reference => reference.BlobSha256)
            .Distinct()
            .ToListAsync(cancellationToken);

        var removed = await db.AttachmentReferences.Where(reference => orphanedIds.Contains(reference.Id))
            .ExecuteDeleteAsync(cancellationToken);

        return new StagingAttachmentCleanupResult(removed, candidateBlobHashes);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

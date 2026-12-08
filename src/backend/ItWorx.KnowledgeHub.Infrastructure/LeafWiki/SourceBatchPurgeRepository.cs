using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ItWorx.KnowledgeHub.Application.Migration;
using ItWorx.KnowledgeHub.Contracts.Migration;
using ItWorx.KnowledgeHub.Domain.Migration;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.LeafWiki;

/// <summary>
/// Controlled hard purge for a reviewed external source batch. It is deliberately
/// identifier-driven and blocks whenever the database contains related content outside
/// the supplied batch boundary.
/// </summary>
public sealed class SourceBatchPurgeRepository(KnowledgeHubDbContext db) : ISourceBatchPurgeRepository
{
    public async Task<SourceBatchPurgeInspection> InspectAsync(SourceBatchPurgeSelection selection, CancellationToken cancellationToken) =>
        (await BuildPlanAsync(selection, cancellationToken)).Inspection;

    public async Task<SourceBatchPurgeExecution> PurgeAsync(
        SourceBatchPurgeSelection selection,
        string expectedConfirmationHash,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var plan = await BuildPlanAsync(selection, cancellationToken);
        if (!plan.Inspection.IsSafe || !string.Equals(plan.Inspection.ConfirmationHash, expectedConfirmationHash, StringComparison.Ordinal))
        {
            await transaction.RollbackAsync(cancellationToken);
            return new SourceBatchPurgeExecution(plan.Inspection, 0, 0, 0, 0, 0, 0, 0, 0, 0, []);
        }

        var ids = plan.PageIds;
        var removedProvenance = await db.ImportProvenances
            .Where(provenance => (provenance.TargetEntityType == ImportTargetEntityType.Page && ids.Contains(provenance.TargetEntityId))
                || (provenance.TargetEntityType == ImportTargetEntityType.AttachmentReference && plan.RemovableReferenceIds.Contains(provenance.TargetEntityId)))
            .ExecuteDeleteAsync(cancellationToken);
        var removedItems = plan.RemovableImportJobIds.Count == 0 ? 0 : await db.ImportItems
            .Where(item => plan.RemovableImportJobIds.Contains(item.ImportJobId))
            .ExecuteDeleteAsync(cancellationToken);
        var removedJobs = plan.RemovableImportJobIds.Count == 0 ? 0 : await db.ImportJobs
            .Where(job => plan.RemovableImportJobIds.Contains(job.Id))
            .ExecuteDeleteAsync(cancellationToken);

        var removedUsages = await db.AttachmentUsages
            .Where(usage => usage.PageId != null && ids.Contains(usage.PageId.Value))
            .ExecuteDeleteAsync(cancellationToken);
        var removedDrafts = await db.Drafts
            .Where(draft => draft.PageId != null && ids.Contains(draft.PageId.Value))
            .ExecuteDeleteAsync(cancellationToken);
        var removedLinks = await db.PageLinks
            .Where(link => ids.Contains(link.SourcePageId) || (link.TargetPageId != null && ids.Contains(link.TargetPageId.Value)))
            .ExecuteDeleteAsync(cancellationToken);
        var removedRevisions = await db.PageRevisions
            .Where(revision => ids.Contains(revision.PageId))
            .ExecuteDeleteAsync(cancellationToken);
        var removedReferences = plan.RemovableReferenceIds.Count == 0 ? 0 : await db.AttachmentReferences
            .Where(reference => plan.RemovableReferenceIds.Contains(reference.Id))
            .ExecuteDeleteAsync(cancellationToken);
        if (plan.OrphanedBlobSha256s.Count > 0)
        {
            await db.AttachmentBlobs.Where(blob => plan.OrphanedBlobSha256s.Contains(blob.Sha256))
                .ExecuteDeleteAsync(cancellationToken);
        }

        var removedPages = await db.Pages.Where(page => ids.Contains(page.Id)).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new SourceBatchPurgeExecution(
            plan.Inspection, removedPages, removedRevisions, removedDrafts, removedLinks,
            removedUsages, removedReferences, removedJobs, removedItems, removedProvenance,
            plan.OrphanedBlobSha256s);
    }

    private async Task<PurgePlan> BuildPlanAsync(SourceBatchPurgeSelection selection, CancellationToken cancellationToken)
    {
        var blockers = new List<string>();
        var source = selection.Source?.Trim().ToLowerInvariant() ?? string.Empty;
        var batchId = selection.BatchId?.Trim() ?? string.Empty;
        var requestedEvidence = selection.Pages ?? [];
        var evidence = requestedEvidence
            .Where(item => item.PageId != Guid.Empty)
            .GroupBy(item => item.PageId)
            .Select(group => group.First())
            .OrderBy(item => item.PageId)
            .ToList();
        var ids = evidence.Select(item => item.PageId).ToList();
        if (string.IsNullOrWhiteSpace(batchId)) blockers.Add("Een expliciete batch-ID is vereist.");
        if (!System.Text.RegularExpressions.Regex.IsMatch(source, "^[a-z0-9-]{1,64}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant)) blockers.Add("De bronnaam bevat ongeldige tekens.");
        if (ids.Count == 0) blockers.Add("De gecontroleerde lijst met page-ID's is leeg.");
        if (requestedEvidence.Count != evidence.Count) blockers.Add("De gecontroleerde lijst bevat ontbrekende of dubbele page-ID's.");
        if (evidence.Any(item => !IsSha256(item.ContentHash))) blockers.Add("De gecontroleerde lijst bevat een ongeldige content-hash.");

        var pages = ids.Count == 0
            ? []
            : await db.Pages.AsNoTracking().Where(page => ids.Contains(page.Id))
                .Select(page => new PageCandidate(page.Id, page.ParentPageId, page.ContentHash, page.TagsValue))
                .ToListAsync(cancellationToken);
        if (pages.Count != ids.Count) blockers.Add($"{ids.Count - pages.Count} opgegeven pagina('s) bestaan niet meer.");

        var expectedHashes = evidence.ToDictionary(item => item.PageId, item => item.ContentHash, EqualityComparer<Guid>.Default);
        var changedPages = pages.Count(page => !expectedHashes.TryGetValue(page.Id, out var expectedHash)
            || !string.Equals(page.ContentHash, expectedHash, StringComparison.OrdinalIgnoreCase));
        if (changedPages > 0) blockers.Add($"{changedPages} opgegeven pagina('s) komen niet meer overeen met de gevalideerde bronhash.");

        var sourceTag = $"source:{source}";
        var invalidTagged = pages.Count(page => !page.Tags.Contains(sourceTag, StringComparer.OrdinalIgnoreCase));
        if (invalidTagged > 0) blockers.Add($"{invalidTagged} opgegeven pagina('s) dragen niet de vereiste tag {sourceTag}.");

        var allPageTags = await db.Pages.AsNoTracking()
            .Select(page => new PageCandidate(page.Id, page.ParentPageId, page.ContentHash, page.TagsValue))
            .ToListAsync(cancellationToken);
        var allSourcePageIds = allPageTags
            .Where(page => page.Tags.Contains(sourceTag, StringComparer.OrdinalIgnoreCase))
            .Select(page => page.Id)
            .ToHashSet();
        var unlistedSourcePages = allSourcePageIds.Except(ids).Count();
        if (unlistedSourcePages > 0) blockers.Add($"{unlistedSourcePages} {sourceTag}-pagina('s) vallen buiten de gecontroleerde batchlijst.");

        var generatedOutsideBatch = allPageTags.Count(page => !ids.Contains(page.Id)
            && page.Tags.Any(tag => string.Equals(tag, "source-derived", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tag, "curated", StringComparison.OrdinalIgnoreCase)
                || tag.StartsWith("curation-key:", StringComparison.OrdinalIgnoreCase)));
        if (generatedOutsideBatch > 0) blockers.Add($"{generatedOutsideBatch} afgeleide bronpagina('s) zijn niet betrouwbaar aan deze batch gekoppeld.");

        var externalParents = pages.Count(page => page.ParentPageId is { } parentId && !ids.Contains(parentId));
        if (externalParents > 0) blockers.Add($"{externalParents} doelpagina('s) hangen onder een niet-geselecteerde pagina.");
        var incomingLinks = await db.PageLinks.AsNoTracking()
            .CountAsync(link => link.TargetPageId != null && ids.Contains(link.TargetPageId.Value) && !ids.Contains(link.SourcePageId), cancellationToken);
        if (incomingLinks > 0) blockers.Add($"{incomingLinks} backlink(s) vanuit behouden pagina's zouden breken.");
        var projectDocuments = await db.ProjectDocuments.AsNoTracking().CountAsync(document => ids.Contains(document.PageId), cancellationToken);
        var projectUpdates = await db.ProjectUpdates.AsNoTracking().CountAsync(update => update.PageId != null && ids.Contains(update.PageId.Value), cancellationToken);
        var decisions = await db.DecisionRecords.AsNoTracking().CountAsync(decision => ids.Contains(decision.PageId), cancellationToken);
        var runbooks = await db.RunbookProfiles.AsNoTracking().CountAsync(runbook => ids.Contains(runbook.PageId), cancellationToken);
        if (projectDocuments + projectUpdates + decisions + runbooks > 0) blockers.Add("Geselecteerde pagina's zijn gekoppeld aan behouden project- of runbookgegevens.");

        var usages = await db.AttachmentUsages.AsNoTracking()
            .Where(usage => usage.PageId != null && ids.Contains(usage.PageId.Value))
            .Select(usage => usage.AttachmentReferenceId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var sharedReferenceIds = usages.Count == 0 ? [] : await db.AttachmentUsages.AsNoTracking()
            .Where(usage => usages.Contains(usage.AttachmentReferenceId)
                && (usage.PageId == null || !ids.Contains(usage.PageId.Value)))
            .Select(usage => usage.AttachmentReferenceId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var removableReferenceIds = usages.Except(sharedReferenceIds).ToList();
        var removableReferences = removableReferenceIds.Count == 0 ? [] : await db.AttachmentReferences.AsNoTracking()
            .Where(reference => removableReferenceIds.Contains(reference.Id))
            .Select(reference => new { reference.Id, reference.BlobSha256 })
            .ToListAsync(cancellationToken);
        var candidateHashes = removableReferences.Select(reference => reference.BlobSha256).Distinct().ToList();
        var retainedHashes = candidateHashes.Count == 0 ? [] : await db.AttachmentReferences.AsNoTracking()
            .Where(reference => candidateHashes.Contains(reference.BlobSha256) && !removableReferenceIds.Contains(reference.Id))
            .Select(reference => reference.BlobSha256)
            .Distinct()
            .ToListAsync(cancellationToken);
        var orphanedHashes = candidateHashes.Except(retainedHashes, StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToList();

        var provenance = await db.ImportProvenances.AsNoTracking()
            .Where(record => (record.TargetEntityType == ImportTargetEntityType.Page && ids.Contains(record.TargetEntityId))
                || (record.TargetEntityType == ImportTargetEntityType.AttachmentReference && removableReferenceIds.Contains(record.TargetEntityId)))
            .ToListAsync(cancellationToken);
        var importJobIds = provenance.Select(record => record.ImportJobId).Distinct().ToList();
        var sharedImportJobs = importJobIds.Count == 0 ? 0 : await db.ImportProvenances.AsNoTracking()
            .CountAsync(record => importJobIds.Contains(record.ImportJobId)
                && !((record.TargetEntityType == ImportTargetEntityType.Page && ids.Contains(record.TargetEntityId))
                    || (record.TargetEntityType == ImportTargetEntityType.AttachmentReference && removableReferenceIds.Contains(record.TargetEntityId))), cancellationToken);
        if (sharedImportJobs > 0) blockers.Add("Een gekoppelde importjob bevat ook niet-geselecteerde records.");
        var removableJobs = sharedImportJobs == 0 ? importJobIds : [];
        var importItems = removableJobs.Count == 0 ? 0 : await db.ImportItems.AsNoTracking()
            .CountAsync(item => removableJobs.Contains(item.ImportJobId), cancellationToken);

        var pageCount = pages.Count;
        var inspection = new SourceBatchPurgeInspection(
            blockers.Count == 0,
            ConfirmationHash(batchId, source, evidence, pages, usages.Count, orphanedHashes.Count, blockers),
            pageCount,
            pages.Count(page => page.ParentPageId is not null),
            await db.PageRevisions.AsNoTracking().CountAsync(revision => ids.Contains(revision.PageId), cancellationToken),
            await db.Drafts.AsNoTracking().CountAsync(draft => draft.PageId != null && ids.Contains(draft.PageId.Value), cancellationToken),
            await db.PageLinks.AsNoTracking().CountAsync(link => ids.Contains(link.SourcePageId) || (link.TargetPageId != null && ids.Contains(link.TargetPageId.Value)), cancellationToken),
            await db.AttachmentUsages.AsNoTracking().CountAsync(usage => usage.PageId != null && ids.Contains(usage.PageId.Value), cancellationToken),
            removableReferenceIds.Count,
            orphanedHashes.Count,
            retainedHashes.Count,
            removableJobs.Count,
            importItems,
            provenance.Count,
            pages.Sum(page => page.Tags.Count(tag => string.Equals(tag, sourceTag, StringComparison.OrdinalIgnoreCase)
                || tag.StartsWith("course:", StringComparison.OrdinalIgnoreCase)
                || tag.StartsWith("canvas:", StringComparison.OrdinalIgnoreCase))),
            pageCount,
            generatedOutsideBatch,
            allPageTags.Count - pageCount,
            blockers);

        return new PurgePlan(inspection, ids, removableReferenceIds, orphanedHashes, removableJobs);
    }

    private static string ConfirmationHash(
        string batchId,
        string source,
        IReadOnlyList<SourceBatchPurgePageEvidence> evidence,
        IReadOnlyList<PageCandidate> pages,
        int usages,
        int blobs,
        IReadOnlyList<string> blockers)
    {
        var pageState = string.Join(',', pages.OrderBy(page => page.Id).Select(page => $"{page.Id:N}:{page.ContentHash}:{string.Join(',', page.Tags.Order(StringComparer.OrdinalIgnoreCase))}"));
        var expectedState = string.Join(',', evidence.OrderBy(page => page.PageId).Select(page => $"{page.PageId:N}:{page.ContentHash}"));
        var value = string.Join("|", [batchId, source, expectedState, pageState, usages.ToString(CultureInfo.InvariantCulture), blobs.ToString(CultureInfo.InvariantCulture), string.Join(";", blockers)]);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    }

    private static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(static character => char.IsAsciiHexDigit(character));

    private sealed record PageCandidate(Guid Id, Guid? ParentPageId, string ContentHash, string[] Tags);
    private sealed record PurgePlan(
        SourceBatchPurgeInspection Inspection,
        IReadOnlyList<Guid> PageIds,
        IReadOnlyList<Guid> RemovableReferenceIds,
        IReadOnlyList<string> OrphanedBlobSha256s,
        IReadOnlyList<Guid> RemovableImportJobIds);
}

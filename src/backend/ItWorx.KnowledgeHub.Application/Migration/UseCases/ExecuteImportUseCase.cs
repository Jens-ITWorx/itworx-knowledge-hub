using ItWorx.KnowledgeHub.Application.Attachments;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Domain.Attachments;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Domain.Migration;

namespace ItWorx.KnowledgeHub.Application.Migration.UseCases;

public sealed record ExecuteImportCommand(Guid JobId, string SourceRootPath, Guid ActorId, string? CorrelationId);

public enum ExecuteImportStatus
{
    Success,
    JobNotFound,
    NotPlanReady,
    SourceChanged,
    PlanChanged
}

public sealed record ExecuteImportResult(
    ExecuteImportStatus Status,
    int Imported,
    int Skipped,
    int Failed,
    bool SourceUnchangedAfterExecution,
    IReadOnlyList<string> Diagnostics);

/// <summary>
/// docs/17-leafwiki-migration.md execution: re-validates the source and plan hash have
/// not changed since preflight, then creates each planned page — parents strictly
/// before children regardless of the plan's own item order — inside per-item
/// checkpoints, recording <see cref="ImportProvenance"/> for every created row (the
/// authoritative rollback scope). Never overwrites a page that already exists for a
/// given source item unless that exact item was already imported by this workspace
/// with unchanged content (docs: "exact rerun duplicate: skip idempotently").
/// </summary>
public sealed class ExecuteImportUseCase(
    IImportRepository imports,
    IPageRepository pages,
    IAttachmentRepository attachments,
    IAttachmentBlobStore blobStore,
    IContentSignatureDetector signatureDetector,
    ILeafWikiSourceReader sourceReader,
    IEnumerable<ILeafWikiAdapter> adapters,
    LinkResolutionService linkResolution,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<ExecuteImportResult> ExecuteAsync(ExecuteImportCommand command, CancellationToken cancellationToken)
    {
        var job = await imports.FindJobAsync(command.JobId, cancellationToken);
        if (job is null)
        {
            return new ExecuteImportResult(ExecuteImportStatus.JobNotFound, 0, 0, 0, true, []);
        }

        if (job.Status != Domain.Migration.ImportJobStatus.PlanReady)
        {
            return new ExecuteImportResult(ExecuteImportStatus.NotPlanReady, 0, 0, 0, true, []);
        }

        var beforeFingerprint = await sourceReader.DiscoverAndFingerprintAsync(command.SourceRootPath, cancellationToken);
        if (beforeFingerprint.ManifestSha256 != job.SourceFingerprintSha256)
        {
            // "Resume only when source and plan fingerprints still match."
            return new ExecuteImportResult(ExecuteImportStatus.SourceChanged, 0, 0, 0, false, []);
        }

        var adapter = adapters.FirstOrDefault(candidate => candidate.Name == job.AdapterName)
            ?? throw new InvalidOperationException($"No registered adapter named '{job.AdapterName}'.");
        var plan = await adapter.BuildPlanAsync(command.SourceRootPath, beforeFingerprint, cancellationToken);
        if (plan.PlanHash != job.PlanHash)
        {
            return new ExecuteImportResult(ExecuteImportStatus.PlanChanged, 0, 0, 0, true, []);
        }

        job.MarkExecuting(timeProvider.GetUtcNow());
        await imports.SaveChangesAsync(cancellationToken);

        var sourceIdToPageId = new Dictionary<string, Guid>(StringComparer.Ordinal);
        int imported = 0, skipped = 0, failed = 0;
        var diagnostics = new List<string>();

        var remaining = new List<ImportPlanItem>(plan.Items);
        var progressGuard = 0;

        while (remaining.Count > 0 && progressGuard++ <= plan.Items.Count)
        {
            var processedThisPass = new List<ImportPlanItem>();

            foreach (var item in remaining)
            {
                if (item.ProposedParentSourceIdentity is { } parentId && !sourceIdToPageId.ContainsKey(parentId))
                {
                    continue;
                }

                await ProcessItemAsync(job, item, sourceIdToPageId, command, diagnostics,
                    onImported: () => imported++,
                    onSkipped: () => skipped++,
                    onFailed: () => failed++,
                    cancellationToken);

                processedThisPass.Add(item);
            }

            if (processedThisPass.Count == 0)
            {
                break;
            }

            var processedSet = processedThisPass.ToHashSet();
            remaining = remaining.Where(item => !processedSet.Contains(item)).ToList();
        }

        foreach (var stuck in remaining)
        {
            var importItem = ImportItem.Planned(job.Id, stuck.SourceIdentity, stuck.Kind, stuck.SourceSha256);
            importItem.MarkFailed("Kon niet worden geïmporteerd: bovenliggende pagina werd nooit opgelost (mogelijk een cyclus in de bron).");
            imports.AddItem(importItem);
            failed++;
            diagnostics.Add($"{stuck.SourceIdentity}: bovenliggende pagina onopgelost.");
        }

        if (remaining.Count > 0)
        {
            await imports.SaveChangesAsync(cancellationToken);
        }

        // A second link-resolution pass over every page created in *this* run, now
        // that every imported page identity exists — docs/17-leafwiki-migration.md:
        // "convert internal links after all page identities are mapped". Without this,
        // a page created earlier in dependency order (e.g. a parent container) that
        // references a page created later (e.g. one of its own children) would
        // otherwise resolve as if that target didn't exist, purely because of
        // execution order rather than any real ambiguity.
        foreach (var (sourceIdentity, pageId) in sourceIdToPageId)
        {
            var planItem = plan.Items.FirstOrDefault(candidate => candidate.SourceIdentity == sourceIdentity);
            if (planItem is null || planItem.Markdown.Length == 0)
            {
                continue;
            }

            var page = await pages.FindAsync(pageId, cancellationToken);
            if (page is null)
            {
                continue;
            }

            var resolution = await linkResolution.ResolveAsync(
                job.WorkspaceId, pageId, page.CurrentRevisionNumber, planItem.Markdown, cancellationToken);
            pages.ReplaceLinks(pageId, resolution.Links);
        }

        await imports.SaveChangesAsync(cancellationToken);

        var afterFingerprint = await sourceReader.DiscoverAndFingerprintAsync(command.SourceRootPath, cancellationToken);
        var sourceUnchanged = afterFingerprint.ManifestSha256 == job.SourceFingerprintSha256;
        if (!sourceUnchanged)
        {
            diagnostics.Add("KRITIEK: de bron is gewijzigd tijdens de import. Dit blokkeert voltooiing.");
        }

        var now = timeProvider.GetUtcNow();
        job.MarkCompleted(imported, skipped, sourceUnchanged ? failed : failed + 1, now);
        await imports.SaveChangesAsync(cancellationToken);

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                command.ActorId,
                Source: "import",
                Action: job.Status == Domain.Migration.ImportJobStatus.Completed ? "import.completed" : "import.failed",
                TargetType: "import_job",
                TargetId: job.Id.ToString(),
                Summary: $"Import '{job.AdapterName}': {imported} geïmporteerd, {skipped} overgeslagen, {failed} mislukt.",
                command.CorrelationId,
                now),
            cancellationToken);

        return new ExecuteImportResult(ExecuteImportStatus.Success, imported, skipped, failed, sourceUnchanged, diagnostics);
    }

    private async Task ProcessItemAsync(
        ImportJob job,
        ImportPlanItem item,
        Dictionary<string, Guid> sourceIdToPageId,
        ExecuteImportCommand command,
        List<string> diagnostics,
        Action onImported,
        Action onSkipped,
        Action onFailed,
        CancellationToken cancellationToken)
    {
        var existingItem = await imports.FindItemAsync(job.Id, item.SourceIdentity, cancellationToken);
        if (existingItem is not null)
        {
            if (existingItem.TargetPageId is { } existingPageId)
            {
                sourceIdToPageId[item.SourceIdentity] = existingPageId;
            }

            return;
        }

        var importItem = ImportItem.Planned(job.Id, item.SourceIdentity, item.Kind, item.SourceSha256);
        imports.AddItem(importItem);
        var now = timeProvider.GetUtcNow();

        try
        {
            // The authoritative idempotency check happens here, against the live
            // database, regardless of how the item was classified during preflight:
            // BuildPlanAsync is called fresh at execute time too (to re-verify the
            // plan hash), so a `Conflict` value computed during a *separate* preflight
            // call is never actually attached to these freshly rebuilt items.
            var prior = await imports.FindPriorSuccessfulImportAsync(job.WorkspaceId, job.AdapterName, item.SourceIdentity, cancellationToken);
            if (prior is not null && prior.SourceSha256 == item.SourceSha256)
            {
                if (prior.TargetPageId is { } priorPageId && await pages.FindAsync(priorPageId, cancellationToken) is not null)
                {
                    importItem.MarkSkipped("Al eerder geïmporteerd met identieke inhoud.");
                    sourceIdToPageId[item.SourceIdentity] = priorPageId;
                    onSkipped();
                    await imports.SaveChangesAsync(cancellationToken);
                    return;
                }

                // The prior target no longer exists (e.g. a previous import was rolled
                // back) — import fresh rather than silently doing nothing.
            }

            var parentPageId = item.ProposedParentSourceIdentity is { } parentSourceId
                ? sourceIdToPageId.GetValueOrDefault(parentSourceId)
                : (Guid?)null;

            // Attachments are created *before* the page so the imported Markdown can be
            // rewritten to point at the attachment references this import just created.
            // A source-relative image link ("/assets/<id>/diagram.png") means nothing to
            // this application: left as-is, every imported image renders as a broken
            // image even though the bytes were imported correctly.
            var referenceIdByAssetPath = new Dictionary<string, Guid>(StringComparer.Ordinal);
            foreach (var assetPath in item.AttachmentSourcePaths)
            {
                var referenceId = await ImportAttachmentAsync(job, importItem, command.SourceRootPath, assetPath, diagnostics, cancellationToken);
                if (referenceId is { } created)
                {
                    referenceIdByAssetPath[assetPath] = created;
                }
            }

            var markdown = RewriteAssetLinks(item.Markdown, referenceIdByAssetPath);

            var title = PageTitle.Create(item.ProposedTitle);
            var siblings = await pages.GetSiblingsAsync(job.WorkspaceId, parentPageId, includeTrashed: false, cancellationToken);
            var sortKey = siblings.Count == 0 ? SortKey.First() : SortKey.Next(siblings[^1].SortKey);

            var page = Page.Create(job.WorkspaceId, parentPageId, sortKey, title, DocumentType.WikiPage, markdown, job.ActorId, now);
            pages.Add(page);

            foreach (var referenceId in referenceIdByAssetPath.Values)
            {
                attachments.AddUsage(AttachmentUsage.ForPage(referenceId, page.Id, now));
            }

            var resolution = await linkResolution.ResolveAsync(job.WorkspaceId, page.Id, page.CurrentRevisionNumber, markdown, cancellationToken);
            pages.ReplaceLinks(page.Id, resolution.Links);
            pages.AddRevision(PageRevision.FromPage(page, "Geïmporteerd vanuit LeafWiki."));

            importItem.MarkImported(page.Id);
            sourceIdToPageId[item.SourceIdentity] = page.Id;
            imports.AddProvenance(ImportProvenance.Create(job.Id, importItem.Id, ImportTargetEntityType.Page, page.Id, now));

            await imports.SaveChangesAsync(cancellationToken);
            onImported();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            importItem.MarkFailed(ex.Message);
            diagnostics.Add($"{item.SourceIdentity}: {ex.Message}");
            await imports.SaveChangesAsync(cancellationToken);
            onFailed();
        }
    }

    /// <summary>
    /// Rewrites every source asset link this item actually imported into the
    /// application's own attachment URL, so imported images and file links resolve in
    /// the target instead of pointing at a path that only existed in the source
    /// export. Only links whose bytes were genuinely imported are rewritten; a
    /// rejected or missing asset keeps its original text (and its diagnostic/warning)
    /// rather than being silently rewritten to a URL that serves nothing.
    /// </summary>
    internal static string RewriteAssetLinks(string markdown, IReadOnlyDictionary<string, Guid> referenceIdByAssetPath)
    {
        if (referenceIdByAssetPath.Count == 0 || markdown.Length == 0)
        {
            return markdown;
        }

        var rewritten = markdown;
        foreach (var (assetPath, referenceId) in referenceIdByAssetPath)
        {
            var target = $"](/api/v1/attachments/{referenceId}/content)";
            rewritten = rewritten
                .Replace($"](/{assetPath})", target, StringComparison.Ordinal)
                .Replace($"]({assetPath})", target, StringComparison.Ordinal);
        }

        return rewritten;
    }

    /// <summary>
    /// Imports one asset's bytes and returns the created attachment reference id, or
    /// <c>null</c> when the asset was skipped (unreadable, or a file type this
    /// application refuses to serve). The caller attaches page usage afterwards, once
    /// the page it belongs to exists.
    /// </summary>
    private async Task<Guid?> ImportAttachmentAsync(
        ImportJob job,
        ImportItem importItem,
        string sourceRootPath,
        string assetRelativePath,
        List<string> diagnostics,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await sourceReader.OpenFileAsync(sourceRootPath, assetRelativePath, cancellationToken);
            var quarantined = await blobStore.WriteToQuarantineAsync(stream, cancellationToken);
            var committed = false;

            try
            {
                var prefix = await blobStore.ReadQuarantinePrefixAsync(quarantined.QuarantineToken, 4096, cancellationToken);
                var filename = Domain.Attachments.SafeFilename.Create(Path.GetFileName(assetRelativePath));
                var signature = signatureDetector.Detect(prefix, null, filename.LastExtension());

                if (signature.DeliveryPolicy == AttachmentDeliveryPolicy.Rejected)
                {
                    diagnostics.Add($"{assetRelativePath}: bestandstype '{signature.DetectedMediaType}' overgeslagen (niet toegestaan).");
                    return null;
                }

                var now = timeProvider.GetUtcNow();
                var existingBlob = await attachments.FindBlobAsync(quarantined.Sha256, cancellationToken);
                if (existingBlob is null)
                {
                    await blobStore.CommitAsync(quarantined.QuarantineToken, quarantined.Sha256, cancellationToken);
                    committed = true;
                    attachments.AddBlob(AttachmentBlob.Create(
                        quarantined.Sha256, quarantined.ByteLength, signature.DetectedMediaType, signature.DeliveryPolicy, now));
                }

                var reference = AttachmentReference.Create(job.WorkspaceId, quarantined.Sha256, filename.Value, job.ActorId, now);
                attachments.AddReference(reference);
                imports.AddProvenance(ImportProvenance.Create(job.Id, importItem.Id, ImportTargetEntityType.AttachmentReference, reference.Id, now));
                return reference.Id;
            }
            finally
            {
                if (!committed)
                {
                    await blobStore.DiscardQuarantineAsync(quarantined.QuarantineToken, cancellationToken);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
            diagnostics.Add($"{assetRelativePath}: bijlage kon niet worden geïmporteerd ({ex.Message}).");
        }

        return null;
    }
}

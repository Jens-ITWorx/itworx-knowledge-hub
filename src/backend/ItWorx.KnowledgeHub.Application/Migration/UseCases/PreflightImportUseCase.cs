using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Domain.Migration;

namespace ItWorx.KnowledgeHub.Application.Migration.UseCases;

public sealed record PreflightImportCommand(
    Guid WorkspaceId,
    string SourceRootPath,
    string IdempotencyKey,
    Guid ActorId,
    string? CorrelationId);

public enum PreflightImportStatus
{
    Success,
    NoApplicableAdapter,
    AlreadyPreflighted
}

public sealed record PreflightImportResult(
    PreflightImportStatus Status,
    ImportJob? Job,
    ImportPlan? Plan,
    IReadOnlyList<string> Blockers,
    IReadOnlyList<string> Warnings);

/// <summary>
/// docs/17-leafwiki-migration.md preflight: discovers and fingerprints the source,
/// selects an adapter, builds a plan, and classifies conflicts against this
/// workspace's *own prior imports* (the target's live hierarchy is re-checked
/// authoritatively at execute time, once each item's real parent page exists). No
/// target mutation happens here beyond recording the plan itself
/// (docs: "no target mutation occurs during preflight" — this reads as "no page/
/// attachment content", not "no import bookkeeping row").
/// </summary>
public sealed class PreflightImportUseCase(
    ILeafWikiSourceReader sourceReader,
    ILeafWikiAdapterCatalog adapterCatalog,
    IImportRepository imports,
    TimeProvider timeProvider)
{
    public async Task<PreflightImportResult> ExecuteAsync(PreflightImportCommand command, CancellationToken cancellationToken)
    {
        var existingJob = await imports.FindJobByIdempotencyKeyAsync(command.WorkspaceId, command.IdempotencyKey, cancellationToken);
        if (existingJob is not null)
        {
            return new PreflightImportResult(PreflightImportStatus.AlreadyPreflighted, existingJob, null, [], []);
        }

        var fingerprint = await sourceReader.DiscoverAndFingerprintAsync(command.SourceRootPath, cancellationToken);
        var selection = await adapterCatalog.SelectAdapterAsync(command.SourceRootPath, fingerprint, cancellationToken);

        if (selection is null)
        {
            return new PreflightImportResult(
                PreflightImportStatus.NoApplicableAdapter,
                null,
                null,
                ["Geen adapter kan deze bron interpreteren. Zie de individuele analyseresultaten voor details."],
                []);
        }

        var rawPlan = await selection.Adapter.BuildPlanAsync(command.SourceRootPath, fingerprint, cancellationToken);
        var classifiedItems = new List<ImportPlanItem>(rawPlan.Items.Count);

        foreach (var item in rawPlan.Items)
        {
            var prior = await imports.FindPriorSuccessfulImportAsync(command.WorkspaceId, selection.Adapter.Name, item.SourceIdentity, cancellationToken);
            classifiedItems.Add(prior switch
            {
                null => item,
                { SourceSha256: var priorHash } when priorHash == item.SourceSha256 =>
                    item with { Conflict = ImportConflictClassification.ExactRerunDuplicate, ConflictDetail = "Al eerder geïmporteerd; wordt bij uitvoering overgeslagen." },
                _ => item with { Conflict = ImportConflictClassification.SamePathDifferentContent, ConflictDetail = "Bron gewijzigd sinds de vorige import van dit item." }
            });
        }

        var plan = rawPlan with { Items = classifiedItems };
        var now = timeProvider.GetUtcNow();

        var job = ImportJob.CreateDiscovered(
            command.WorkspaceId, selection.Adapter.Name, fingerprint.ManifestSha256, command.IdempotencyKey, command.ActorId, fingerprint.Entries.Count, now);
        imports.AddJob(job);
        job.MarkPlanReady(plan.PlanHash, plan.Items.Count);

        await imports.SaveChangesAsync(cancellationToken);

        return new PreflightImportResult(PreflightImportStatus.Success, job, plan, [], selection.Warnings.Concat(plan.Warnings).ToList());
    }
}

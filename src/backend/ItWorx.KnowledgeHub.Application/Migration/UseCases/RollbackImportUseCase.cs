using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Domain.Migration;

namespace ItWorx.KnowledgeHub.Application.Migration.UseCases;

public sealed record RollbackImportCommand(Guid JobId, Guid ActorId, string? CorrelationId);

public enum RollbackImportStatus
{
    Success,
    JobNotFound,
    NothingToRollBack
}

public sealed record RollbackImportResult(
    RollbackImportStatus Status,
    int RemovedPages,
    int PreservedPages,
    int RemovedAttachments);

/// <summary>
/// docs/17-leafwiki-migration.md rollback: removes exactly the target rows this job's
/// own <see cref="ImportProvenance"/> created, using <see cref="IPageRollbackRepository"/>
/// so a page a user has since edited is *preserved*, never deleted — "preserve any
/// subsequent user-edited target... rather than deleting it". Never touches the
/// source, and never touches content this job did not itself create.
/// </summary>
public sealed class RollbackImportUseCase(
    IImportRepository imports,
    IPageRollbackRepository pageRollback,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<RollbackImportResult> ExecuteAsync(RollbackImportCommand command, CancellationToken cancellationToken)
    {
        var job = await imports.FindJobAsync(command.JobId, cancellationToken);
        if (job is null)
        {
            return new RollbackImportResult(RollbackImportStatus.JobNotFound, 0, 0, 0);
        }

        if (job.Status is not (ImportJobStatus.Completed or ImportJobStatus.Failed))
        {
            return new RollbackImportResult(RollbackImportStatus.NothingToRollBack, 0, 0, 0);
        }

        var provenance = await imports.GetProvenanceForJobAsync(job.Id, cancellationToken);

        var pageIds = provenance
            .Where(p => p.TargetEntityType == ImportTargetEntityType.Page)
            .Select(p => p.TargetEntityId)
            .Distinct()
            .ToList();
        var attachmentReferenceIds = provenance
            .Where(p => p.TargetEntityType == ImportTargetEntityType.AttachmentReference)
            .Select(p => p.TargetEntityId)
            .Distinct()
            .ToList();

        // "Never edited since import" = still exactly revision 1 and still attributed
        // to the import's own actor — the same signal Publish() itself updates on
        // every ordinary edit, so no new domain field was needed to detect this.
        var (removedPages, preservedPages) = await pageRollback.RemoveUneditedImportedPagesAsync(pageIds, job.ActorId, cancellationToken);

        var removedAttachments = await pageRollback.RemoveOrphanedImportedAttachmentsAsync(attachmentReferenceIds, cancellationToken);

        var now = timeProvider.GetUtcNow();
        job.MarkRolledBack(now);
        await imports.SaveChangesAsync(cancellationToken);

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                command.ActorId,
                Source: "import",
                Action: "import.rolled_back",
                TargetType: "import_job",
                TargetId: job.Id.ToString(),
                Summary: $"Import teruggedraaid: {removedPages} pagina('s) verwijderd, {preservedPages} bewaard wegens latere bewerking.",
                command.CorrelationId,
                now),
            cancellationToken);

        return new RollbackImportResult(RollbackImportStatus.Success, removedPages, preservedPages, removedAttachments);
    }
}

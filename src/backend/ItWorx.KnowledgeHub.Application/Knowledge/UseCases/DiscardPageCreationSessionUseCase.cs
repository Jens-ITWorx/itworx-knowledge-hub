using ItWorx.KnowledgeHub.Application.Attachments;
using ItWorx.KnowledgeHub.Application.Audit;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public enum DiscardPageCreationSessionStatus
{
    Success,
    NotFound,
    AlreadyCommitted
}

public sealed record DiscardPageCreationSessionResult(DiscardPageCreationSessionStatus Status, int AttachmentsRemoved)
{
    public static DiscardPageCreationSessionResult Success(int attachmentsRemoved) =>
        new(DiscardPageCreationSessionStatus.Success, attachmentsRemoved);

    public static DiscardPageCreationSessionResult Failure(DiscardPageCreationSessionStatus status) => new(status, 0);
}

/// <summary>
/// Explicit compensation for an abandoned staging session
/// (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md — "cleanupfout" scenario):
/// removes every attachment usage still owned by the session and any attachment
/// reference that removal leaves with no other usage at all, then marks the session
/// discarded. The two steps are deliberately *not* required to be one transaction —
/// if the reference cleanup succeeds but marking the session discarded then fails
/// (e.g. a transient database error), retrying this same use case is always safe:
/// cleanup of an already-clean session is a no-op, and the session's status update is
/// re-attempted from the same still-Open row. No content is ever lost either way —
/// the worst outcome of any interruption here is an already-cleaned-up session that
/// still technically reads as "Open" until a successful retry, never data loss.
/// </summary>
public sealed class DiscardPageCreationSessionUseCase(
    IPageCreationSessionRepository sessions,
    IAttachmentRepository attachments,
    OrphanedBlobGarbageCollector blobGarbageCollector,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<DiscardPageCreationSessionResult> ExecuteAsync(
        Guid workspaceId, Guid sessionId, Guid actorId, string? correlationId, CancellationToken cancellationToken)
    {
        var session = await sessions.FindAsync(workspaceId, sessionId, cancellationToken);
        if (session is null)
        {
            return DiscardPageCreationSessionResult.Failure(DiscardPageCreationSessionStatus.NotFound);
        }

        if (session.Status == Domain.Knowledge.PageCreationSessionStatus.Committed)
        {
            return DiscardPageCreationSessionResult.Failure(DiscardPageCreationSessionStatus.AlreadyCommitted);
        }

        var cleanup = await attachments.RemoveOrphanedStagingAttachmentsAsync(session.Id, cancellationToken);

        session.MarkDiscarded(timeProvider.GetUtcNow());
        await sessions.SaveChangesAsync(cancellationToken);

        var removedBlobs = await blobGarbageCollector.CollectAsync(cleanup.CandidateBlobHashes, cancellationToken);

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                actorId,
                Source: "web",
                Action: "page-creation-session.discarded",
                TargetType: "page_creation_session",
                TargetId: session.Id.ToString(),
                Summary: $"Staging-sessie verwijderd ({cleanup.ReferencesRemoved} niet-gebruikte bijlage(n) opgeruimd, {removedBlobs} blob(s) definitief verwijderd).",
                correlationId,
                timeProvider.GetUtcNow()),
            cancellationToken);

        return DiscardPageCreationSessionResult.Success(cleanup.ReferencesRemoved);
    }
}

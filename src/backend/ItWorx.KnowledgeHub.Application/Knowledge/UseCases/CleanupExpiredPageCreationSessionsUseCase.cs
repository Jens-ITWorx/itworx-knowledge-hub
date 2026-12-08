using ItWorx.KnowledgeHub.Application.Attachments;
using ItWorx.KnowledgeHub.Application.Audit;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record StagingCleanupRunResult(
    int SessionsExpired,
    int SessionsClaimed,
    int SessionsLostRace,
    int AttachmentReferencesRemoved,
    int BlobsRemoved,
    IReadOnlyList<string> Errors)
{
    public static readonly StagingCleanupRunResult Empty = new(0, 0, 0, 0, 0, []);
}

/// <summary>
/// Reclaims every <see cref="Domain.Knowledge.PageCreationSession"/> that is still
/// <c>Open</c> past its expiry — a session a user opened (uploaded an attachment or
/// two into) and then simply abandoned without ever publishing or explicitly
/// discarding it (docs/adr/ADR-029-v2-r5-final-hardening.md). Runs periodically from
/// <c>StagingSessionCleanupBackgroundService</c>, and can also be invoked once,
/// synchronously, from the admin "run cleanup now" action — both paths share this exact
/// logic so their behavior (and safety guarantees) never diverge.
///
/// Safety properties:
/// <list type="bullet">
/// <item>Bounded batch size — never a single long-running scan/lock.</item>
/// <item>Per-session atomic claim (<see cref="IPageCreationSessionRepository.TryClaimExpiredAsync"/>)
/// — two concurrent workers can never double-process the same session.</item>
/// <item>A still-<c>Open</c>, not-yet-expired session is structurally unreachable by
/// the initial query and additionally re-checked by the claim's own <c>WHERE</c>
/// clause — an active user is never interrupted mid-session.</item>
/// <item>Physical blob deletion only ever runs through <see cref="OrphanedBlobGarbageCollector"/>,
/// which re-verifies "still unreferenced" under a per-content-hash lock immediately
/// before deleting — a shared blob used elsewhere is never touched.</item>
/// <item>One session's failure (a transient database error, a filesystem error) is
/// caught and reported in the returned result's <see cref="StagingCleanupRunResult.Errors"/>
/// — it never aborts the rest of the batch, and the session (not yet claimed, or
/// claimed but not fully cleaned) is simply picked up again on the next run; every step
/// besides the claim itself is idempotent to retry. Deliberately does not depend on
/// <c>Microsoft.Extensions.Logging</c> itself (no Application-layer use case does,
/// keeping Application's dependency surface to Domain/Contracts only) — the caller
/// (<c>StagingSessionCleanupBackgroundService</c>, in the API layer) logs from the
/// returned result instead.</item>
/// </list>
/// </summary>
public sealed class CleanupExpiredPageCreationSessionsUseCase(
    IPageCreationSessionRepository sessions,
    IAttachmentRepository attachments,
    OrphanedBlobGarbageCollector blobGarbageCollector,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    /// <summary>Read-only preview for the admin "run cleanup now" dry-run: reports how
    /// many sessions are currently expired-and-claimable, without claiming, deleting or
    /// writing anything — safe to call as often as wanted.</summary>
    public async Task<StagingCleanupRunResult> PreviewAsync(int batchSize, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var expiredIds = await sessions.FindExpiredOpenSessionIdsAsync(now, batchSize, cancellationToken);
        return expiredIds.Count == 0
            ? StagingCleanupRunResult.Empty
            : new StagingCleanupRunResult(expiredIds.Count, 0, 0, 0, 0, []);
    }

    public async Task<StagingCleanupRunResult> ExecuteAsync(int batchSize, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var expiredIds = await sessions.FindExpiredOpenSessionIdsAsync(now, batchSize, cancellationToken);
        if (expiredIds.Count == 0)
        {
            return StagingCleanupRunResult.Empty;
        }

        var claimed = 0;
        var lostRace = 0;
        var referencesRemoved = 0;
        var blobsRemoved = 0;
        var errors = new List<string>();

        foreach (var sessionId in expiredIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (!await sessions.TryClaimExpiredAsync(sessionId, now, cancellationToken))
                {
                    lostRace++;
                    continue;
                }

                claimed++;

                var cleanup = await attachments.RemoveOrphanedStagingAttachmentsAsync(sessionId, cancellationToken);
                referencesRemoved += cleanup.ReferencesRemoved;

                var removedBlobs = await blobGarbageCollector.CollectAsync(cleanup.CandidateBlobHashes, cancellationToken);
                blobsRemoved += removedBlobs;

                await auditEvents.RecordAsync(
                    new AuditEventRecord(
                        AuditActorKind.System,
                        ActorId: null,
                        Source: "staging-cleanup",
                        Action: "page-creation-session.expired-cleanup",
                        TargetType: "page_creation_session",
                        TargetId: sessionId.ToString(),
                        Summary: $"Verlopen staging-sessie automatisch opgeruimd ({cleanup.ReferencesRemoved} bijlage(n), {removedBlobs} blob(s) definitief verwijderd).",
                        CorrelationId: null,
                        timeProvider.GetUtcNow()),
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                errors.Add($"{sessionId}: {ex.Message}");
            }
        }

        return new StagingCleanupRunResult(expiredIds.Count, claimed, lostRace, referencesRemoved, blobsRemoved, errors);
    }
}

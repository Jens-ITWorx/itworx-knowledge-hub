using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge;

/// <summary>Application-facing persistence port for the staged page-creation flow
/// (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md). Workspace-scoped, not
/// creator-scoped: any Editor in the workspace may act on any open session, matching
/// how any Editor may already edit any page — staging introduces no new per-resource
/// ownership rule.</summary>
public interface IPageCreationSessionRepository
{
    Task<PageCreationSession?> FindAsync(Guid workspaceId, Guid sessionId, CancellationToken cancellationToken);

    void Add(PageCreationSession session);

    /// <summary>Every still-<c>Open</c> session whose <c>ExpiresAt</c> has already
    /// passed, oldest-first, bounded to <paramref name="batchSize"/> so a single
    /// cleanup pass can never scan/lock the whole table — used by
    /// <c>CleanupExpiredPageCreationSessionsUseCase</c>. Workspace-unscoped by design:
    /// the cleanup worker reclaims across every workspace in one pass.</summary>
    Task<IReadOnlyList<Guid>> FindExpiredOpenSessionIdsAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken);

    /// <summary>Atomically claims one expired session for cleanup: a single conditional
    /// <c>UPDATE ... WHERE id = @id AND status = Open AND expires_at &lt; @now</c>,
    /// translated directly to SQL (no row is loaded into the change tracker first) so
    /// two concurrent cleanup workers racing the same session ID can never both "win" —
    /// exactly one <c>SaveChangesAsync</c>-free UPDATE affects a row. Returns
    /// <see langword="false"/> if the session was not claimable (already committed,
    /// already discarded, or no longer expired — e.g. a racing legitimate use of the
    /// session right at its expiry boundary).</summary>
    Task<bool> TryClaimExpiredAsync(Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Every currently-<c>Open</c> session, expired or not — the admin
    /// "active staging sessions" figure.</summary>
    Task<int> CountOpenSessionsAsync(CancellationToken cancellationToken);

    /// <summary>Currently-<c>Open</c> sessions whose expiry has already passed but have
    /// not yet been claimed by a cleanup pass — the admin "expired, pending cleanup"
    /// figure.</summary>
    Task<int> CountExpiredOpenSessionsAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Commits pending changes made through this repository alone (session
    /// creation, discard). The commit path deliberately does *not* use this — see
    /// <c>CommitPageCreationSessionUseCase</c>, which lets <c>IPageRepository</c>'s own
    /// <c>SaveChangesAsync</c> commit the session's status change atomically with the
    /// new page and its attachments, the same "no SaveChangesAsync of its own for the
    /// shared-transaction path" pattern already used by <c>IOutboxRepository</c>.
    /// </summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

namespace ItWorx.KnowledgeHub.Domain.Knowledge;

/// <summary>
/// Server-side staging area for creating a new page that may need attachments
/// inserted before the page is ever visible to any reader (docs/adr/ADR-025-v2-r1-
/// data-integrity-remediation.md). An attachment uploaded into an open session is
/// already a real, workspace-scoped, individually addressable
/// <see cref="Attachments.AttachmentReference"/> the moment it is uploaded — this
/// session only tracks *ownership* (via <see cref="Attachments.AttachmentUsage"/>)
/// until a single atomic commit either turns it into a real page (moving every
/// staged usage to that page in the same transaction) or the session is explicitly
/// discarded (compensating cleanup of any now-orphaned attachments). No half-
/// published page — with broken links or partially attached files — can ever become
/// visible: a page only starts existing at all once <see cref="MarkCommitted"/>'s
/// caller successfully commits the whole unit of work.
/// </summary>
public sealed class PageCreationSession
{
    private PageCreationSession(
        Guid id,
        Guid workspaceId,
        Guid? parentPageId,
        Guid createdBy,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt,
        PageCreationSessionStatus status,
        Guid? committedPageId,
        DateTimeOffset? closedAt)
    {
        Id = id;
        WorkspaceId = workspaceId;
        ParentPageId = parentPageId;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        Status = status;
        CommittedPageId = committedPageId;
        ClosedAt = closedAt;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Guid? ParentPageId { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public PageCreationSessionStatus Status { get; private set; }

    public Guid? CommittedPageId { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public bool IsOpen => Status == PageCreationSessionStatus.Open;

    public bool IsExpired(DateTimeOffset now) => now > ExpiresAt;

    public static PageCreationSession Open(
        Guid workspaceId, Guid? parentPageId, Guid actorId, DateTimeOffset now, TimeSpan lifespan) =>
        new(
            Guid.NewGuid(),
            workspaceId,
            parentPageId,
            actorId,
            now,
            now.Add(lifespan),
            PageCreationSessionStatus.Open,
            committedPageId: null,
            closedAt: null);

    /// <summary>Throws if the session is not currently open — a second commit racing
    /// the first (two tabs, a retried request without a matching idempotency key,
    /// etc.) must never silently succeed twice or silently no-op; the caller maps this
    /// to a precondition-failed response, not an unhandled exception.</summary>
    public void MarkCommitted(Guid pageId, DateTimeOffset now)
    {
        if (!IsOpen)
        {
            throw new InvalidOperationException($"Cannot commit a page-creation session in status {Status}.");
        }

        Status = PageCreationSessionStatus.Committed;
        CommittedPageId = pageId;
        ClosedAt = now;
    }

    /// <summary>Idempotent: discarding an already-discarded session is a safe no-op
    /// (a retried discard request must not fail), but a committed session can never be
    /// discarded — its page is real, published content by then.</summary>
    public void MarkDiscarded(DateTimeOffset now)
    {
        if (Status == PageCreationSessionStatus.Committed)
        {
            throw new InvalidOperationException("Cannot discard a page-creation session that was already committed.");
        }

        if (Status == PageCreationSessionStatus.Discarded)
        {
            return;
        }

        Status = PageCreationSessionStatus.Discarded;
        ClosedAt = now;
    }
}

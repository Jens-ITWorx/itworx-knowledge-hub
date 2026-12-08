namespace ItWorx.KnowledgeHub.Domain.Attachments;

/// <summary>
/// Connects an <see cref="AttachmentReference"/> to exactly one typed owner. Modeled as
/// separate nullable, constrained columns rather than an unconstrained polymorphic
/// "owner type" string column (docs/08-database-schema.md explicitly calls out this
/// choice as requiring an ADR — see docs/adr/ADR-013-m4-attachments-and-leafwiki-migration.md).
/// A second owner type was added in V2-R1 (docs/adr/ADR-025-v2-r1-data-integrity-
/// remediation.md) for an attachment uploaded before its page exists yet — a
/// <see cref="Knowledge.PageCreationSession"/> — following exactly the extension plan
/// ADR-013 already called out: a new nullable FK column plus a widened "exactly one
/// owner" check constraint, not a change to <see cref="PageId"/>'s existing shape.
/// A third, proposal-owned type retains trusted-intake evidence until the later
/// publication workflow explicitly transfers it.
/// A fourth, project-owned type is used for the current project icon and its single
/// retained prior reference during icon rotation.
/// Deleting a usage does not remove the shared blob — orphan cleanup follows retention
/// separately.
/// </summary>
public sealed class AttachmentUsage
{
    private AttachmentUsage(Guid id, Guid attachmentReferenceId, Guid? pageId, Guid? stagingSessionId, Guid? ingestionProposalId, Guid? projectId, DateTimeOffset createdAt)
    {
        Id = id;
        AttachmentReferenceId = attachmentReferenceId;
        PageId = pageId;
        StagingSessionId = stagingSessionId;
        IngestionProposalId = ingestionProposalId;
        ProjectId = projectId;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid AttachmentReferenceId { get; private set; }

    public Guid? PageId { get; private set; }

    /// <summary>Non-null only while the owning <see cref="Knowledge.PageCreationSession"/>
    /// is still open — <see cref="AttachToPage"/> clears this the moment the session
    /// commits, in the same unit of work as the page being created.</summary>
    public Guid? StagingSessionId { get; private set; }

    /// <summary>Non-null for a source retained by a trusted-intake proposal.  The
    /// proposal remains its owner until the later publication workflow transfers it
    /// to a page in one transaction.</summary>
    public Guid? IngestionProposalId { get; private set; }

    /// <summary>Non-null for a project-owned image such as its uploaded logo.</summary>
    public Guid? ProjectId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static AttachmentUsage ForPage(Guid attachmentReferenceId, Guid pageId, DateTimeOffset now) =>
        new(Guid.NewGuid(), attachmentReferenceId, pageId, stagingSessionId: null, ingestionProposalId: null, projectId: null, now);

    public static AttachmentUsage ForStagingSession(Guid attachmentReferenceId, Guid stagingSessionId, DateTimeOffset now) =>
        new(Guid.NewGuid(), attachmentReferenceId, pageId: null, stagingSessionId, ingestionProposalId: null, projectId: null, now);

    public static AttachmentUsage ForIngestionProposal(Guid attachmentReferenceId, Guid ingestionProposalId, DateTimeOffset now) =>
        new(Guid.NewGuid(), attachmentReferenceId, pageId: null, stagingSessionId: null, ingestionProposalId, projectId: null, now);

    public static AttachmentUsage ForProject(Guid attachmentReferenceId, Guid projectId, DateTimeOffset now) =>
        new(Guid.NewGuid(), attachmentReferenceId, pageId: null, stagingSessionId: null, ingestionProposalId: null, projectId, now);

    /// <summary>Re-points a staged usage at the page that was just created from its
    /// session, in the caller's still-pending <c>SaveChangesAsync</c> — this is what
    /// makes staged-attachment commit atomic with page creation: both changes ride the
    /// same transaction because both are tracked by the same <c>DbContext</c> (see
    /// <c>CommitPageCreationSessionUseCase</c>).</summary>
    public void AttachToPage(Guid pageId)
    {
        PageId = pageId;
        StagingSessionId = null;
    }

    /// <summary>Transfers a published trusted-intake source to its durable page owner.</summary>
    public void TransferProposalToPage(Guid pageId)
    {
        PageId = pageId;
        IngestionProposalId = null;
    }
}

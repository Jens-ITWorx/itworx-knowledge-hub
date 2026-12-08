using ItWorx.KnowledgeHub.Application.Ingestion;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Domain.Attachments;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Ingestion;

namespace ItWorx.KnowledgeHub.Application.Attachments.UseCases;

public sealed record AttachmentContentResult(
    AttachmentReference Reference,
    AttachmentBlob Blob,
    Stream Content);

/// <summary>Who is asking for an attachment's content — resolved once by the endpoint
/// (from the authenticated principal already required by <c>RequireContentAccess</c>)
/// and passed in, so this use case's authorization decision is independently testable
/// from the HTTP layer and does not silently trust endpoint routing alone.</summary>
public sealed record AttachmentRequestor(Guid? UserId, WorkspaceRole? Role)
{
    /// <summary>A service-account (bearer-token) caller. Service accounts are never
    /// granted access to content held by an open page-creation session or an unpublished
    /// ingestion proposal. Ordinary, already-published attachments remain reachable
    /// exactly as before.</summary>
    public bool IsAdministrator => Role == WorkspaceRole.Administrator;

    public static readonly AttachmentRequestor ServiceAccount = new(null, null);
}

/// <summary>
/// Every content request re-authorizes the logical reference
/// (docs/13-attachments.md — "serving"): always invoked behind the same Reader
/// authorization as every other read endpoint, refuses a trashed reference, and — since
/// V2-R5 — refuses a reference that is still owned by an open page-creation staging
/// session unless the requestor is that session's own creator or a workspace
/// Administrator. An unpublished ingestion source is private to its submitter and
/// administrators while it is Received or ChangesRequested, and is readable by
/// Editors+ during review. Before the staging-session fix, a workspace Reader who
/// merely learned or guessed a staged attachment's GUID could read it before the page
/// it belongs to was published (docs/adr/ADR-029-v2-r5-final-hardening.md finding
/// V2-R5-H1) — a content hash or reference GUID alone is never sufficient permission
/// to retrieve a blob.
/// </summary>
public sealed class GetAttachmentContentUseCase(
    IAttachmentRepository attachments,
    IAttachmentBlobStore blobStore,
    IPageCreationSessionRepository stagingSessions,
    IIngestionProposalRepository proposals,
    TimeProvider timeProvider)
{
    public async Task<AttachmentContentResult?> ExecuteAsync(
        Guid workspaceId, Guid referenceId, AttachmentRequestor requestor, CancellationToken cancellationToken)
    {
        var reference = await attachments.FindReferenceAsync(referenceId, cancellationToken);
        if (reference is null || reference.IsTrashed || reference.WorkspaceId != workspaceId)
        {
            return null;
        }

        var usage = await attachments.FindUsageForReferenceAsync(referenceId, cancellationToken);
        if (usage is null)
        {
            // An orphaned reference with no owner at all should never exist in steady
            // state, but never serve one if it somehow does.
            return null;
        }

        if (usage.StagingSessionId is { } stagingSessionId && !await IsAuthorizedForStagedAttachmentAsync(
                workspaceId, stagingSessionId, requestor, cancellationToken))
        {
            // Deliberately the same 404 shape as "does not exist" — an unauthorized
            // caller learns nothing about whether a staged attachment with this GUID
            // exists at all.
            return null;
        }

        if (usage.IngestionProposalId is { } proposalId && !await IsAuthorizedForProposalAttachmentAsync(
                workspaceId, proposalId, requestor, cancellationToken))
        {
            return null;
        }

        var blob = await attachments.FindBlobAsync(reference.BlobSha256, cancellationToken);
        if (blob is null || blob.StorageState is AttachmentStorageState.Missing or AttachmentStorageState.Corrupt)
        {
            return null;
        }

        var stream = await blobStore.OpenReadAsync(blob.Sha256, cancellationToken);
        return new AttachmentContentResult(reference, blob, stream);
    }

    private async Task<bool> IsAuthorizedForStagedAttachmentAsync(
        Guid workspaceId, Guid stagingSessionId, AttachmentRequestor requestor, CancellationToken cancellationToken)
    {
        if (requestor.UserId is null)
        {
            return false;
        }

        var session = await stagingSessions.FindAsync(workspaceId, stagingSessionId, cancellationToken);
        if (session is null || !session.IsOpen || session.IsExpired(timeProvider.GetUtcNow()))
        {
            // The owning session was since discarded/committed, or has expired but the
            // background cleanup worker has not yet reclaimed it — treated the same as
            // "closed" either way (matching CommitPageCreationSessionUseCase's own
            // !session.IsOpen || session.IsExpired(now) check), never served.
            return false;
        }

        return session.CreatedBy == requestor.UserId.Value || requestor.IsAdministrator;
    }

    private async Task<bool> IsAuthorizedForProposalAttachmentAsync(
        Guid workspaceId, Guid proposalId, AttachmentRequestor requestor, CancellationToken cancellationToken)
    {
        if (requestor.UserId is null || requestor.Role is null)
        {
            // Service tokens have attachment-read scope for published content, but
            // unpublished proposal sources remain human-controlled review material.
            return false;
        }

        var proposal = await proposals.FindAsync(workspaceId, proposalId, cancellationToken);
        if (proposal is null)
        {
            // Never serve an attachment whose proposal owner cannot be confirmed.
            return false;
        }

        if (proposal.Status is IngestionProposalStatus.Received or IngestionProposalStatus.ChangesRequested)
        {
            return requestor.UserId == proposal.SubmittedByUserId || requestor.IsAdministrator;
        }

        return requestor.Role is WorkspaceRole.Editor or WorkspaceRole.Administrator;
    }
}

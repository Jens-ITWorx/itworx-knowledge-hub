using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Attachments;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Automation;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Ingestion;
using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Ingestion.UseCases;

public sealed record PublishIngestionProposalCommand(
    Guid WorkspaceId,
    Guid ProposalId,
    string ExpectedETag,
    string IdempotencyKey,
    Guid ActorId,
    string? CorrelationId);

public enum IngestionProposalResultStatus { Success, NotFound, ConcurrencyConflict, InvalidTransition, ValidationFailed, StaleTarget }

public sealed record PublishIngestionProposalResult(
    IngestionProposalResultStatus Status,
    Guid? PageId = null,
    long? PageRevisionNumber = null,
    string? ETag = null,
    IReadOnlyList<string>? Errors = null)
{
    public static PublishIngestionProposalResult Failure(IngestionProposalResultStatus status, IReadOnlyList<string>? errors = null) =>
        new(status, Errors: errors ?? []);
}

/// <summary>
/// Publishes an approved proposal through the existing scoped unit of work. Every
/// repository used here is backed by the same scoped DbContext; this class therefore
/// stages all writes and calls only <see cref="IIngestionProposalRepository.SaveChangesAsync"/>
/// once, without taking an Infrastructure dependency.
/// </summary>
public sealed class PublishIngestionProposalUseCase(
    IIngestionProposalRepository proposals,
    IPageRepository pages,
    LinkResolutionService linkResolution,
    IAttachmentRepository attachments,
    IAuditEventRecorder auditEvents,
    IOutboxRepository outbox,
    TimeProvider timeProvider)
{
    public async Task<PublishIngestionProposalResult> ExecuteAsync(PublishIngestionProposalCommand command, CancellationToken cancellationToken)
    {
        if (command.WorkspaceId == Guid.Empty || command.ProposalId == Guid.Empty || command.ActorId == Guid.Empty ||
            string.IsNullOrWhiteSpace(command.ExpectedETag) || string.IsNullOrWhiteSpace(command.IdempotencyKey) || command.IdempotencyKey.Length > 200)
            return PublishIngestionProposalResult.Failure(IngestionProposalResultStatus.ValidationFailed, ["Ongeldige publicatieaanvraag."]);

        var currentETag = await proposals.GetETagAsync(command.WorkspaceId, command.ProposalId, cancellationToken);
        if (currentETag is null)
            return PublishIngestionProposalResult.Failure(IngestionProposalResultStatus.NotFound);

        var proposal = await proposals.FindForUpdateAsync(command.WorkspaceId, command.ProposalId, command.ExpectedETag, cancellationToken);
        if (proposal is null)
        {
            // The endpoint filter is the normal replay path. This second guard keeps
            // direct callers safe too: a successful publish changes the proposal's
            // ETag, so a transport retry may still carry the original precondition.
            var existing = await proposals.FindAsync(command.WorkspaceId, command.ProposalId, cancellationToken);
            if (existing?.Status == IngestionProposalStatus.Published && existing.PublicationIdempotencyKey == command.IdempotencyKey)
                return new PublishIngestionProposalResult(IngestionProposalResultStatus.Success, existing.PublishedPageId,
                    existing.PublishedPageRevisionNumber, currentETag);
            return PublishIngestionProposalResult.Failure(IngestionProposalResultStatus.ConcurrencyConflict);
        }

        if (proposal.Status == IngestionProposalStatus.Published && proposal.PublicationIdempotencyKey == command.IdempotencyKey)
            return new PublishIngestionProposalResult(IngestionProposalResultStatus.Success, proposal.PublishedPageId,
                proposal.PublishedPageRevisionNumber, currentETag);

        if (proposal.Publication is null)
            return PublishIngestionProposalResult.Failure(IngestionProposalResultStatus.ValidationFailed, ["Het voorstel bevat geen publicatiegegevens."]);

        var now = timeProvider.GetUtcNow();
        var target = await LoadOrCreateTargetAsync(proposal, pages, command.ActorId, now, cancellationToken);
        if (target is null)
        {
            try
            {
                proposal.ReturnToReviewForStaleTarget(command.ActorId, now);
                await proposals.SaveChangesAsync(cancellationToken);
                return PublishIngestionProposalResult.Failure(IngestionProposalResultStatus.StaleTarget);
            }
            catch (ItWorx.KnowledgeHub.Application.Common.ConcurrencyConflictException)
            {
                return PublishIngestionProposalResult.Failure(IngestionProposalResultStatus.ConcurrencyConflict);
            }
        }

        try
        {
            proposal.BeginPublishing(command.ActorId, now);
            var publication = proposal.Publication;
            if (publication.MutationKind == IngestionMutationKind.CreatePage)
            {
                pages.Add(target);
            }
            else
            {
                target.Publish(PageTitle.Create(publication.Title), publication.Markdown,
                    ParseDocumentType(publication.DocumentType), ParseDocumentStatus(publication.DocumentStatus), command.ActorId, now);
            }

            var links = await linkResolution.ResolveAsync(target.WorkspaceId, target.Id, target.CurrentRevisionNumber,
                publication.Markdown, cancellationToken);
            pages.ReplaceLinks(target.Id, links.Links);
            pages.AddRevision(PageRevision.FromPage(target, "Published from approved ingestion proposal."));
            await attachments.TransferProposalUsagesToPageAsync(proposal.Id, target.Id, cancellationToken);
            auditEvents.Add(new AuditEventRecord(AuditActorKind.User, command.ActorId, "knowledge-hub",
                "ingestion-proposal.published", "IngestionProposal", proposal.Id.ToString(),
                "Approved proposal published.", command.CorrelationId ?? proposal.CorrelationId, now));
            outbox.Add(OutboxMessage.Create("ingestion-proposal.published.v1", "ingestion-proposal", proposal.Id.ToString(),
                JsonSerializer.Serialize(new { proposalId = proposal.Id, pageId = target.Id, revisionNumber = target.CurrentRevisionNumber }), now));
            proposal.MarkPublished(command.ActorId, target.Id, target.CurrentRevisionNumber, command.IdempotencyKey, now);
            await proposals.SaveChangesAsync(cancellationToken);
            var etag = await proposals.GetETagAsync(command.WorkspaceId, proposal.Id, cancellationToken);
            return new PublishIngestionProposalResult(IngestionProposalResultStatus.Success, target.Id, target.CurrentRevisionNumber, etag);
        }
        catch (ItWorx.KnowledgeHub.Application.Common.ConcurrencyConflictException)
        {
            return PublishIngestionProposalResult.Failure(IngestionProposalResultStatus.ConcurrencyConflict);
        }
        catch (DomainException ex)
        {
            return PublishIngestionProposalResult.Failure(IngestionProposalResultStatus.InvalidTransition, [ex.Message]);
        }
        catch (ArgumentException ex)
        {
            return PublishIngestionProposalResult.Failure(IngestionProposalResultStatus.ValidationFailed, [ex.Message]);
        }
    }

    private static DocumentType ParseDocumentType(string value) =>
        Enum.TryParse<DocumentType>(value, true, out var result) ? result : throw new ArgumentException("Onbekend documenttype.");

    private static DocumentStatus ParseDocumentStatus(string value) =>
        Enum.TryParse<DocumentStatus>(value, true, out var result) ? result : throw new ArgumentException("Onbekende status.");

    /// <summary>Checks an update target before any page, attachment, audit or outbox
    /// write is staged. A missing, foreign, trashed or stale target is deliberately
    /// represented by null so the caller can return the proposal to review by itself.</summary>
    private static async Task<Page?> LoadOrCreateTargetAsync(IngestionProposal proposal, IPageRepository pages,
        Guid actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var publication = proposal.Publication!;
        if (publication.MutationKind == IngestionMutationKind.UpdatePage)
        {
            var page = await pages.FindAsync(publication.TargetPageId!.Value, cancellationToken);
            if (page is null || page.WorkspaceId != proposal.WorkspaceId || page.IsTrashed)
                return null;
            var currentETag = await pages.GetETagAsync(page.Id, cancellationToken);
            if (!string.Equals(currentETag, publication.ExpectedTargetETag, StringComparison.Ordinal))
                return null;
            return await pages.FindForUpdateAsync(page.Id, publication.ExpectedTargetETag!, cancellationToken);
        }

        if (publication.ParentPageId is { } parentId)
        {
            var parent = await pages.FindAsync(parentId, cancellationToken);
            if (parent is null || parent.WorkspaceId != proposal.WorkspaceId || parent.IsTrashed)
                return null;
        }
        var siblings = await pages.GetSiblingsAsync(proposal.WorkspaceId, publication.ParentPageId, false, cancellationToken);
        var sortKey = siblings.Count == 0 ? SortKey.First() : SortKey.Next(siblings[^1].SortKey);
        return Page.Create(proposal.WorkspaceId, publication.ParentPageId, sortKey, PageTitle.Create(publication.Title),
            ParseDocumentType(publication.DocumentType), ParseDocumentStatus(publication.DocumentStatus), publication.Markdown, actorId, now);
    }
}

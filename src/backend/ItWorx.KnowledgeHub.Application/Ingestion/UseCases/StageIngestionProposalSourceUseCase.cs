using ItWorx.KnowledgeHub.Application.Attachments;
using ItWorx.KnowledgeHub.Application.Attachments.UseCases;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Domain.Ingestion;

namespace ItWorx.KnowledgeHub.Application.Ingestion.UseCases;

public sealed record StageIngestionProposalSourceCommand(
    Guid WorkspaceId,
    Guid ProposalId,
    Guid ActorId,
    string FileName,
    string? ContentType,
    Stream Content,
    string? CorrelationId,
    int MaximumSourceCount,
    string ExpectedETag,
    AuditActorKind ActorKind,
    string AuditSource);

/// <summary>Stages one validated, metadata-only source record. The upload pipeline
/// adds blob/reference/proposal-usage rows to the shared scoped DbContext without a
/// save; this use case appends the source before its one scoped save commits all of
/// those database records together.</summary>
public sealed class StageIngestionProposalSourceUseCase(
    IIngestionProposalRepository proposals,
    IAttachmentRepository attachments,
    IAttachmentBlobStore blobStore,
    UploadAttachmentUseCase uploads,
    IAuditEventRecorder auditEvents,
    AttachmentContentLock contentLock,
    TimeProvider timeProvider)
{
    public async Task<OperationResult> ExecuteAsync(StageIngestionProposalSourceCommand command, CancellationToken cancellationToken)
    {
        if (command.WorkspaceId == Guid.Empty || command.ProposalId == Guid.Empty || command.ActorId == Guid.Empty ||
            string.IsNullOrWhiteSpace(command.FileName))
            return OperationResult.Failure(OperationStatus.ValidationFailed, ["Ongeldige bron."]);

        var currentETag = await proposals.GetETagAsync(command.WorkspaceId, command.ProposalId, cancellationToken);
        if (currentETag is null)
            return OperationResult.Failure(OperationStatus.NotFound);
        if (!string.Equals(currentETag, command.ExpectedETag, StringComparison.Ordinal))
            return OperationResult.Failure(OperationStatus.ConcurrencyConflict);

        var proposal = await proposals.FindForUpdateAsync(command.WorkspaceId, command.ProposalId, command.ExpectedETag, cancellationToken);
        if (proposal is null)
            return OperationResult.Failure(OperationStatus.NotFound);
        if (command.ActorKind == AuditActorKind.ServiceAccount && proposal.IntegrationActorId != command.ActorId)
            return OperationResult.Failure(OperationStatus.NotFound);
        if (proposal.SubmittedByUserId != command.ActorId)
            return OperationResult.Failure(OperationStatus.NotFound);
        if (proposal.Status is not (IngestionProposalStatus.Received or IngestionProposalStatus.ChangesRequested))
            return OperationResult.Failure(OperationStatus.InvalidTransition, ["Bronnen kunnen na de beoordeling niet meer wijzigen."]);
        if (command.MaximumSourceCount < 1 || proposal.Sources.Count >= command.MaximumSourceCount)
            return OperationResult.Failure(OperationStatus.ValidationFailed, ["Maximum aantal bronnen bereikt."]);

        var uploaded = await uploads.ExecuteAsync(new UploadAttachmentCommand(
            command.WorkspaceId,
            AttachmentOwner.ForIngestionProposal(command.ProposalId),
            command.FileName,
            command.ContentType,
            command.Content,
            command.ActorId,
            command.CorrelationId,
            DeferPersistence: true), cancellationToken);
        if (uploaded.Status != UploadAttachmentStatus.Success || uploaded.ReferenceId is null)
            return OperationResult.Failure(uploaded.Status == UploadAttachmentStatus.IngestionProposalNotFound
                ? OperationStatus.NotFound
                : OperationStatus.ValidationFailed, ["Bronbestand is niet geaccepteerd."]);

        if (uploaded.StoredFilename is null || uploaded.DetectedMediaType is null || uploaded.ByteLength is null || uploaded.BlobSha256 is null)
            return OperationResult.Failure(OperationStatus.ValidationFailed, ["Bronbestand kon niet worden vastgelegd."]);

        try
        {
            proposal.AddSource(uploaded.StoredFilename, uploaded.DetectedMediaType, uploaded.ByteLength.Value,
                uploaded.BlobSha256, "accepted", uploaded.ReferenceId.Value);
            proposal.RecordSourceStaged(command.ActorId, timeProvider.GetUtcNow());
            auditEvents.Add(new AuditEventRecord(
                command.ActorKind,
                command.ActorId,
                command.AuditSource,
                "ingestion-proposal.source-staged",
                "ingestion_proposal",
                command.ProposalId.ToString(),
                "Bronbestand veilig geregistreerd.",
                command.CorrelationId,
                timeProvider.GetUtcNow()));
            await proposals.SaveChangesAsync(cancellationToken);
            return OperationResult.Success();
        }
        catch (DomainException)
        {
            await CompensateNewBlobAsync(uploaded, cancellationToken);
            return OperationResult.Failure(OperationStatus.ValidationFailed, ["Bronbestand kon niet worden vastgelegd."]);
        }
        catch (ConcurrencyConflictException)
        {
            await CompensateNewBlobAsync(uploaded, cancellationToken);
            return OperationResult.Failure(OperationStatus.ConcurrencyConflict);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            await CompensateNewBlobAsync(uploaded, cancellationToken);
            throw;
        }
    }

    private async Task CompensateNewBlobAsync(UploadAttachmentResult uploaded, CancellationToken cancellationToken)
    {
        if (!uploaded.NewBlobCommitted || uploaded.BlobSha256 is null)
            return;

        // The physical commit happens before the shared database save. Re-checking
        // under the same content lock used by uploads ensures a failed source write
        // cannot remove a blob another request has since referenced.
        using var lease = await contentLock.AcquireAsync(uploaded.BlobSha256, cancellationToken);
        var unreferenced = await attachments.FindUnreferencedBlobHashesAsync([uploaded.BlobSha256], cancellationToken);
        if (unreferenced.Contains(uploaded.BlobSha256, StringComparer.Ordinal))
            await blobStore.DeleteVerifiedAsync(uploaded.BlobSha256, cancellationToken);
    }
}

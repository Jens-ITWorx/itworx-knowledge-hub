using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Domain.Ingestion;

namespace ItWorx.KnowledgeHub.Application.Ingestion.UseCases;

public sealed record SubmitManualIngestionProposalCommand(Guid WorkspaceId, Guid ProposalId, Guid ActorId, string ExpectedETag);

/// <summary>Human-authored uploads enter the existing approval queue without a
/// synthetic service-account analysis. The endpoint excludes service tokens.</summary>
public sealed class SubmitManualIngestionProposalUseCase(IIngestionProposalRepository proposals, TimeProvider timeProvider)
{
    public async Task<OperationResult> ExecuteAsync(SubmitManualIngestionProposalCommand command, CancellationToken cancellationToken)
    {
        if (command.WorkspaceId == Guid.Empty || command.ProposalId == Guid.Empty || command.ActorId == Guid.Empty ||
            string.IsNullOrWhiteSpace(command.ExpectedETag))
            return OperationResult.Failure(OperationStatus.ValidationFailed, ["Ongeldige indiening."]);

        var current = await proposals.GetETagAsync(command.WorkspaceId, command.ProposalId, cancellationToken);
        if (current is null) return OperationResult.Failure(OperationStatus.NotFound);
        if (!string.Equals(current, command.ExpectedETag, StringComparison.Ordinal))
            return OperationResult.Failure(OperationStatus.ConcurrencyConflict);
        var proposal = await proposals.FindForUpdateAsync(command.WorkspaceId, command.ProposalId, command.ExpectedETag, cancellationToken);
        if (proposal is null || proposal.SubmittedByUserId != command.ActorId)
            return OperationResult.Failure(OperationStatus.NotFound);
        try
        {
            proposal.SubmitManualReview(command.ActorId, timeProvider.GetUtcNow());
            await proposals.SaveChangesAsync(cancellationToken);
            return OperationResult.Success(await proposals.GetETagAsync(command.WorkspaceId, command.ProposalId, cancellationToken));
        }
        catch (DomainException ex) { return OperationResult.Failure(OperationStatus.InvalidTransition, [ex.Message]); }
        catch (ConcurrencyConflictException) { return OperationResult.Failure(OperationStatus.ConcurrencyConflict); }
    }
}

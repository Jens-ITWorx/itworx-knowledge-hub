using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Domain.Ingestion;

namespace ItWorx.KnowledgeHub.Application.Ingestion.UseCases;

/// <summary>Restricted service-account transition: only the account that created a
/// proposal can add analysis and move it to human review. It cannot alter the human
/// manifest/rationale fields or make a review decision.</summary>
public sealed record ApplyIngestionProposalAnalysisCommand(
    Guid WorkspaceId, Guid ProposalId, Guid ActorId, string ExpectedETag, string? Analysis);

public sealed class ApplyIngestionProposalAnalysisUseCase(IIngestionProposalRepository proposals, TimeProvider timeProvider)
{
    public async Task<OperationResult> ExecuteAsync(ApplyIngestionProposalAnalysisCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Analysis))
            return OperationResult.Failure(OperationStatus.ValidationFailed, ["Analyse is vereist."]);
        var current = await proposals.GetETagAsync(command.WorkspaceId, command.ProposalId, cancellationToken);
        if (current is null || !string.Equals(current, command.ExpectedETag, StringComparison.Ordinal))
            return OperationResult.Failure(current is null ? OperationStatus.NotFound : OperationStatus.ConcurrencyConflict);
        var proposal = await proposals.FindForUpdateAsync(command.WorkspaceId, command.ProposalId, command.ExpectedETag, cancellationToken);
        if (proposal is null || proposal.IntegrationActorId != command.ActorId)
            return OperationResult.Failure(OperationStatus.NotFound);
        try
        {
            var now = timeProvider.GetUtcNow();
            proposal.BeginAnalysis(command.ActorId, now);
            proposal.ApplyAnalysis(command.Analysis, command.ActorId, now);
            await proposals.SaveChangesAsync(cancellationToken);
            return OperationResult.Success(await proposals.GetETagAsync(command.WorkspaceId, command.ProposalId, cancellationToken));
        }
        catch (DomainException ex) { return OperationResult.Failure(OperationStatus.InvalidTransition, [ex.Message]); }
        catch (ConcurrencyConflictException) { return OperationResult.Failure(OperationStatus.ConcurrencyConflict); }
    }
}

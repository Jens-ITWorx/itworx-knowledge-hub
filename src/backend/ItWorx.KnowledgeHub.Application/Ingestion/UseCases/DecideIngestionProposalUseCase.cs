using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Domain.Ingestion;

namespace ItWorx.KnowledgeHub.Application.Ingestion.UseCases;

public enum IngestionDecision { RequestChanges, Approve, Reject }
public sealed record DecideIngestionProposalCommand(Guid WorkspaceId, Guid ProposalId, Guid ActorId, string ExpectedETag, IngestionDecision Decision, string? Comment);

public sealed class DecideIngestionProposalUseCase(IIngestionProposalRepository proposals, TimeProvider timeProvider)
{
    public async Task<OperationResult> ExecuteAsync(DecideIngestionProposalCommand command, CancellationToken cancellationToken)
    {
        var current = await proposals.GetETagAsync(command.WorkspaceId, command.ProposalId, cancellationToken);
        if (current is null) return OperationResult.Failure(OperationStatus.NotFound);
        if (!string.Equals(current, command.ExpectedETag, StringComparison.Ordinal)) return OperationResult.Failure(OperationStatus.ConcurrencyConflict);
        var proposal = await proposals.FindForUpdateAsync(command.WorkspaceId, command.ProposalId, command.ExpectedETag, cancellationToken);
        if (proposal is null) return OperationResult.Failure(OperationStatus.ConcurrencyConflict);
        try
        {
            var now = timeProvider.GetUtcNow();
            switch (command.Decision)
            {
                case IngestionDecision.Approve: proposal.Approve(command.ActorId, now); break;
                case IngestionDecision.RequestChanges: proposal.RequestChanges(command.ActorId, command.Comment ?? string.Empty, now); break;
                case IngestionDecision.Reject: proposal.Reject(command.ActorId, command.Comment ?? string.Empty, now); break;
            }
            await proposals.SaveChangesAsync(cancellationToken);
            return OperationResult.Success(await proposals.GetETagAsync(command.WorkspaceId, command.ProposalId, cancellationToken));
        }
        catch (DomainException ex) { return OperationResult.Failure(OperationStatus.InvalidTransition, [ex.Message]); }
        catch (ConcurrencyConflictException) { return OperationResult.Failure(OperationStatus.ConcurrencyConflict); }
    }
}

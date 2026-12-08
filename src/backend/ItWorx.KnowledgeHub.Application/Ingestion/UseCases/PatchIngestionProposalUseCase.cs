using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Domain.Ingestion;

namespace ItWorx.KnowledgeHub.Application.Ingestion.UseCases;

public sealed record PatchIngestionProposalCommand(Guid WorkspaceId, Guid ProposalId, Guid ActorId, string ExpectedETag, string? Manifest, string? Rationale);

public sealed class PatchIngestionProposalUseCase(IIngestionProposalRepository proposals, TimeProvider timeProvider)
{
    public async Task<OperationResult> ExecuteAsync(PatchIngestionProposalCommand command, CancellationToken cancellationToken)
    {
        var current = await proposals.GetETagAsync(command.WorkspaceId, command.ProposalId, cancellationToken);
        if (current is null) return OperationResult.Failure(OperationStatus.NotFound);
        if (!string.Equals(current, command.ExpectedETag, StringComparison.Ordinal)) return OperationResult.Failure(OperationStatus.ConcurrencyConflict);
        var proposal = await proposals.FindForUpdateAsync(command.WorkspaceId, command.ProposalId, command.ExpectedETag, cancellationToken);
        if (proposal is null) return OperationResult.Failure(OperationStatus.ConcurrencyConflict);
        try
        {
            proposal.Edit(command.Manifest, command.Rationale, command.ActorId, timeProvider.GetUtcNow());
            await proposals.SaveChangesAsync(cancellationToken);
            return OperationResult.Success(await proposals.GetETagAsync(command.WorkspaceId, command.ProposalId, cancellationToken));
        }
        catch (DomainException ex) { return OperationResult.Failure(OperationStatus.ValidationFailed, [ex.Message]); }
        catch (ConcurrencyConflictException) { return OperationResult.Failure(OperationStatus.ConcurrencyConflict); }
    }
}

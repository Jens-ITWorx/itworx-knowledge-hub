using ItWorx.KnowledgeHub.Domain.Ingestion;

namespace ItWorx.KnowledgeHub.Application.Ingestion;

/// <summary>Bounded, workspace-scoped queue query for ingestion proposals.</summary>
public sealed record IngestionProposalQuery(
    Guid WorkspaceId,
    IngestionProposalStatus? Status = null,
    Guid? Cursor = null,
    int Limit = 50,
    int Page = 1,
    int? PageSize = null,
    Guid? ProjectId = null,
    Guid? SubmitterId = null,
    int? MinAgeDays = null,
    string? Risk = null,
    string? DocumentType = null,
    Guid? PrivateStatusSubmitterId = null);

/// <summary>A cursor page of ingestion proposals.</summary>
public sealed record IngestionProposalPage(
    IReadOnlyList<IngestionProposal> Items,
    Guid? NextCursor,
    int Page = 1,
    int PageSize = 50,
    long Total = 0);

/// <summary>Application persistence boundary for the durable ingestion review dossier.</summary>
public interface IIngestionProposalRepository
{
    Task<IngestionProposalPage> ListAsync(IngestionProposalQuery query, CancellationToken cancellationToken);
    Task<IngestionProposal?> FindAsync(Guid workspaceId, Guid proposalId, CancellationToken cancellationToken);
    /// <summary>Reads a proposal for endpoint authorization without placing the aggregate
    /// in the scoped unit-of-work change tracker used by later ETag-checked mutations.</summary>
    Task<IngestionProposal?> FindReadOnlyAsync(Guid workspaceId, Guid proposalId, CancellationToken cancellationToken) =>
        FindAsync(workspaceId, proposalId, cancellationToken);
    Task<IngestionProposal?> FindByIdempotencyKeyAsync(Guid workspaceId, string idempotencyKey, CancellationToken cancellationToken);
    Task<string?> GetETagAsync(Guid workspaceId, Guid proposalId, CancellationToken cancellationToken);
    Task<IngestionProposal?> FindForUpdateAsync(Guid workspaceId, Guid proposalId, string expectedETag, CancellationToken cancellationToken);
    void Add(IngestionProposal proposal);
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}

namespace ItWorx.KnowledgeHub.Application.Ingestion;

/// <summary>Minimal source metadata needed to safely identify one retained proposal
/// attachment usage. It intentionally carries no source content, path, URL or token.</summary>
public sealed record IngestionSourceRetentionCandidate(
    Guid ProposalId,
    Guid SourceId,
    Guid AttachmentReferenceId,
    DateTimeOffset CreatedAt);

/// <summary>Bounded retention query and the shared proposal unit of work.</summary>
public interface IIngestionSourceRetentionRepository
{
    Task<IReadOnlyList<IngestionSourceRetentionCandidate>> FindExpiredProposalSourcesAsync(
        DateTimeOffset createdOnOrBefore,
        int batchSize,
        CancellationToken cancellationToken);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}

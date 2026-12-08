using ItWorx.KnowledgeHub.Domain.Migration;

namespace ItWorx.KnowledgeHub.Application.Migration;

public interface IImportRepository
{
    Task<ImportJob?> FindJobAsync(Guid jobId, CancellationToken cancellationToken);

    Task<ImportJob?> FindJobByIdempotencyKeyAsync(Guid workspaceId, string idempotencyKey, CancellationToken cancellationToken);

    void AddJob(ImportJob job);

    Task<ImportItem?> FindItemAsync(Guid jobId, string sourceIdentity, CancellationToken cancellationToken);

    void AddItem(ImportItem item);

    void AddProvenance(ImportProvenance provenance);

    Task<IReadOnlyList<ImportProvenance>> GetProvenanceForJobAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>Finds a prior *successful* import of the same source item anywhere in
    /// this workspace (any job, not just the current one) whose target page still
    /// exists — the idempotency check for "re-running an accepted plan"
    /// (docs/17-leafwiki-migration.md).</summary>
    Task<ImportItem?> FindPriorSuccessfulImportAsync(
        Guid workspaceId, string adapterName, string sourceIdentity, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

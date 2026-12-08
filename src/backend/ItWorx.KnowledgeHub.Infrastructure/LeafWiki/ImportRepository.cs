using ItWorx.KnowledgeHub.Application.Migration;
using ItWorx.KnowledgeHub.Domain.Migration;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.LeafWiki;

public sealed class ImportRepository(KnowledgeHubDbContext db) : IImportRepository
{
    public Task<ImportJob?> FindJobAsync(Guid jobId, CancellationToken cancellationToken) =>
        db.ImportJobs.FirstOrDefaultAsync(job => job.Id == jobId, cancellationToken);

    public Task<ImportJob?> FindJobByIdempotencyKeyAsync(Guid workspaceId, string idempotencyKey, CancellationToken cancellationToken) =>
        db.ImportJobs.FirstOrDefaultAsync(
            job => job.WorkspaceId == workspaceId && job.IdempotencyKey == idempotencyKey, cancellationToken);

    public void AddJob(ImportJob job) => db.ImportJobs.Add(job);

    public Task<ImportItem?> FindItemAsync(Guid jobId, string sourceIdentity, CancellationToken cancellationToken) =>
        db.ImportItems.FirstOrDefaultAsync(item => item.ImportJobId == jobId && item.SourceIdentity == sourceIdentity, cancellationToken);

    public void AddItem(ImportItem item) => db.ImportItems.Add(item);

    public void AddProvenance(ImportProvenance provenance) => db.ImportProvenances.Add(provenance);

    public async Task<IReadOnlyList<ImportProvenance>> GetProvenanceForJobAsync(Guid jobId, CancellationToken cancellationToken) =>
        await db.ImportProvenances.AsNoTracking()
            .Where(provenance => provenance.ImportJobId == jobId)
            .ToListAsync(cancellationToken);

    public async Task<ImportItem?> FindPriorSuccessfulImportAsync(
        Guid workspaceId, string adapterName, string sourceIdentity, CancellationToken cancellationToken)
    {
        var jobIds = await db.ImportJobs.AsNoTracking()
            .Where(job => job.WorkspaceId == workspaceId && job.AdapterName == adapterName)
            .Select(job => job.Id)
            .ToListAsync(cancellationToken);

        if (jobIds.Count == 0)
        {
            return null;
        }

        return await db.ImportItems.AsNoTracking()
            .Where(item => jobIds.Contains(item.ImportJobId)
                && item.SourceIdentity == sourceIdentity
                && item.Status == ImportItemStatus.Imported
                && item.TargetPageId != null)
            .OrderByDescending(item => item.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

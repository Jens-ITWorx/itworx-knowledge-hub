using ItWorx.KnowledgeHub.Application.Automation;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Automation;

public sealed class ServiceAccountRepository(KnowledgeHubDbContext db) : IServiceAccountRepository
{
    public Task<ServiceAccount?> FindAsync(Guid serviceAccountId, CancellationToken cancellationToken) =>
        db.ServiceAccounts.FirstOrDefaultAsync(account => account.Id == serviceAccountId, cancellationToken);

    public async Task<IReadOnlyList<ServiceAccount>> ListAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        await db.ServiceAccounts.AsNoTracking()
            .Where(account => account.WorkspaceId == workspaceId)
            .OrderBy(account => account.Name)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ServiceAccountToken>> GetTokensAsync(Guid serviceAccountId, CancellationToken cancellationToken) =>
        await db.ServiceAccountTokens.AsNoTracking()
            .Where(token => token.ServiceAccountId == serviceAccountId)
            .OrderByDescending(token => token.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task<ServiceAccountToken?> FindTokenAsync(Guid tokenId, CancellationToken cancellationToken) =>
        db.ServiceAccountTokens.FirstOrDefaultAsync(token => token.Id == tokenId, cancellationToken);

    public async Task<(ServiceAccount Account, ServiceAccountToken Token)?> FindByPublicIdAsync(
        string publicId, CancellationToken cancellationToken)
    {
        var token = await db.ServiceAccountTokens.FirstOrDefaultAsync(row => row.PublicId == publicId, cancellationToken);
        if (token is null)
        {
            return null;
        }

        var account = await db.ServiceAccounts.FirstOrDefaultAsync(row => row.Id == token.ServiceAccountId, cancellationToken);
        return account is null ? null : (account, token);
    }

    public void Add(ServiceAccount account) => db.ServiceAccounts.Add(account);

    public void AddToken(ServiceAccountToken token) => db.ServiceAccountTokens.Add(token);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

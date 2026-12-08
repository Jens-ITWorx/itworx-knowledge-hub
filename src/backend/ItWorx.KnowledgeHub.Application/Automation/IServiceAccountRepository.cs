using ItWorx.KnowledgeHub.Domain.Automation;

namespace ItWorx.KnowledgeHub.Application.Automation;

public sealed record ServiceAccountWithTokens(ServiceAccount Account, IReadOnlyList<ServiceAccountToken> Tokens);

public interface IServiceAccountRepository
{
    Task<ServiceAccount?> FindAsync(Guid serviceAccountId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ServiceAccount>> ListAsync(Guid workspaceId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ServiceAccountToken>> GetTokensAsync(Guid serviceAccountId, CancellationToken cancellationToken);

    Task<ServiceAccountToken?> FindTokenAsync(Guid tokenId, CancellationToken cancellationToken);

    /// <summary>Looks up an active token by its public ID, together with its owning
    /// account — the hot path for every bearer-authenticated request, so this is a
    /// single indexed lookup, never a table scan.</summary>
    Task<(ServiceAccount Account, ServiceAccountToken Token)?> FindByPublicIdAsync(string publicId, CancellationToken cancellationToken);

    void Add(ServiceAccount account);

    void AddToken(ServiceAccountToken token);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

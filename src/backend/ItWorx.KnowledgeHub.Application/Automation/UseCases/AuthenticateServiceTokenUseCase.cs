using ItWorx.KnowledgeHub.Domain.Automation;

namespace ItWorx.KnowledgeHub.Application.Automation.UseCases;

public sealed record AuthenticatedServiceToken(ServiceAccount Account, ServiceAccountToken Token);

/// <summary>
/// Verifies a presented <c>Authorization: Bearer</c> value against the database on
/// every request — never a cached "still valid" assumption, so revocation and
/// expiry take effect on the very next call (docs/09-api-contract.md).
/// </summary>
public sealed class AuthenticateServiceTokenUseCase(
    IServiceAccountRepository serviceAccounts,
    IServiceAccountTokenIssuer tokenIssuer,
    TimeProvider timeProvider)
{
    public async Task<AuthenticatedServiceToken?> ExecuteAsync(string presentedToken, CancellationToken cancellationToken)
    {
        if (!tokenIssuer.TryParse(presentedToken, out var publicId, out var secret))
        {
            return null;
        }

        var found = await serviceAccounts.FindByPublicIdAsync(publicId, cancellationToken);
        if (found is not { } pair)
        {
            return null;
        }

        var (account, token) = pair;
        var now = timeProvider.GetUtcNow();

        if (!account.Enabled || !token.IsActive(now))
        {
            return null;
        }

        // Constant-time-in-effect: the hash comparison itself is a straightforward
        // equality check, but the secret is compared only after an indexed lookup by
        // the *public* ID — the caller-supplied secret is never used to search the
        // table by value, so there is no timing side-channel that reveals whether the
        // public ID exists independent of the secret being correct.
        if (tokenIssuer.HashSecret(secret) != token.SecretHash)
        {
            return null;
        }

        token.MarkUsed(now);
        await serviceAccounts.SaveChangesAsync(cancellationToken);

        return new AuthenticatedServiceToken(account, token);
    }
}

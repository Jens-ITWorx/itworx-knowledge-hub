namespace ItWorx.KnowledgeHub.Application.Identity;

public sealed record IssuedRecoveryToken(string RawToken, DateTimeOffset ExpiresAt);

/// <summary>
/// Operator-issued single-use password-recovery tokens (see docs/12-auth-security.md,
/// "Operator-issued recovery"). Only a non-reversible verifier is ever persisted; the raw
/// token is returned once, at issuance, for the administrator to deliver out of band.
/// </summary>
public interface IRecoveryTokenService
{
    Task<IssuedRecoveryToken> IssueAsync(Guid userId, Guid issuedByUserId, CancellationToken cancellationToken);

    /// <summary>Validates and consumes a token atomically. Returns the associated user
    /// ID, or <see langword="null"/> when the token is missing, expired or already
    /// used.</summary>
    Task<Guid?> RedeemAsync(string rawToken, CancellationToken cancellationToken);
}

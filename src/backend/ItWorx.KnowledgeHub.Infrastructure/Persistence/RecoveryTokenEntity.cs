namespace ItWorx.KnowledgeHub.Infrastructure.Persistence;

/// <summary>Stores only a SHA-256 verifier of the raw recovery token — never the token
/// itself (docs/12-auth-security.md).</summary>
public sealed class RecoveryTokenEntity
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public Guid IssuedByUserId { get; set; }

    public required string VerifierHash { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? ConsumedAt { get; set; }
}

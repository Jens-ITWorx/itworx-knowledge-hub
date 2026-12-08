namespace ItWorx.KnowledgeHub.Domain.Automation;

/// <summary>
/// A hashed, revocable bearer credential for one <see cref="ServiceAccount"/>. The full
/// secret is never persisted — only a SHA-256 verifier
/// (docs/09-api-contract.md: "The API never returns or logs the secret."). The public
/// ID is stored in the clear to make lookup by presented token O(1) without a table
/// scan, and is safe to display back to the operator after issuance (it is not itself
/// a credential).
/// </summary>
public sealed class ServiceAccountToken
{
    private ServiceAccountToken(
        Guid id,
        Guid serviceAccountId,
        string publicId,
        string secretHash,
        DateTimeOffset createdAt,
        DateTimeOffset? expiresAt,
        DateTimeOffset? lastUsedAt,
        DateTimeOffset? revokedAt)
    {
        Id = id;
        ServiceAccountId = serviceAccountId;
        PublicId = publicId;
        SecretHash = secretHash;
        // Not a constructor parameter: EF Core's constructor-binding materialization
        // only binds parameters whose name matches a mapped property, and this array
        // property is deliberately named ScopesValue (not "scopes") — same pattern as
        // Page.TagsValue / Project.TechnologiesValue (see agent memory's EF ctor
        // param-name binding note).
        ScopesValue = [];
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        LastUsedAt = lastUsedAt;
        RevokedAt = revokedAt;
    }

    public Guid Id { get; }

    public Guid ServiceAccountId { get; }

    public string PublicId { get; }

    public string SecretHash { get; }

    /// <summary>Persisted, mapped scope list — same normalized-array pattern as
    /// <c>Page.TagsValue</c>/<c>Project.TechnologiesValue</c>. Validated against
    /// <see cref="Scopes.All"/> by the caller (<see cref="Create"/>).</summary>
    public string[] ScopesValue { get; private set; }

    public IReadOnlyList<string> Scopes => ScopesValue;

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset? ExpiresAt { get; }

    public DateTimeOffset? LastUsedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public static ServiceAccountToken Create(
        Guid serviceAccountId, string publicId, string secretHash, IEnumerable<string> scopes,
        DateTimeOffset? expiresAt, DateTimeOffset now)
    {
        var normalizedScopes = scopes.Where(Automation.Scopes.IsValid).Distinct(StringComparer.Ordinal).ToArray();
        if (normalizedScopes.Length == 0)
        {
            throw new ArgumentException("At least one valid scope is required.", nameof(scopes));
        }

        var token = new ServiceAccountToken(Guid.NewGuid(), serviceAccountId, publicId, secretHash, now, expiresAt, null, null);
        token.ScopesValue = normalizedScopes;
        return token;
    }

    public bool HasScope(string scope) => ScopesValue.Contains(scope, StringComparer.Ordinal);

    public bool IsActive(DateTimeOffset now) =>
        RevokedAt is null && (ExpiresAt is null || ExpiresAt.Value > now);

    public void MarkUsed(DateTimeOffset now)
    {
        LastUsedAt = now;
    }

    public void Revoke(DateTimeOffset now)
    {
        RevokedAt ??= now;
    }
}

namespace ItWorx.KnowledgeHub.Contracts.Automation;

public sealed record CreateServiceAccountRequest(string Name, string Description, IReadOnlyList<string> Scopes);

public sealed record IssueServiceAccountTokenRequest(IReadOnlyList<string> Scopes);

/// <summary>The raw token appears exactly once, in this response, and is never
/// retrievable again (docs/09-api-contract.md).</summary>
public sealed record CreatedServiceAccountToken(Guid ServiceAccountId, Guid TokenId, string RawToken);

public sealed record ServiceAccountTokenSummary(
    Guid Id, string PublicId, IReadOnlyList<string> Scopes, DateTimeOffset CreatedAt,
    DateTimeOffset? LastUsedAt, DateTimeOffset? ExpiresAt, DateTimeOffset? RevokedAt);

public sealed record ServiceAccountSummary(
    Guid Id, string Name, string Description, bool Enabled, DateTimeOffset CreatedAt,
    IReadOnlyList<ServiceAccountTokenSummary> Tokens);

public sealed record ServiceAccountListResponse(IReadOnlyList<ServiceAccountSummary> Items);

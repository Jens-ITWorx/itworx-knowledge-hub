namespace ItWorx.KnowledgeHub.Contracts.Auth;

/// <summary>
/// Reported to any caller, authenticated or not. An anonymous caller only ever sees
/// <c>authenticated: false</c> plus whether setup is required — nothing about whether a
/// given account exists.
/// </summary>
public sealed record SessionResponse(
    bool Authenticated,
    bool SetupRequired,
    Guid? UserId,
    string? DisplayName,
    string? Email,
    Guid? WorkspaceId,
    string? Role,
    FeatureFlagsResponse? Features);

/// <summary>
/// Server-derived flags that are safe to use for authenticated UI navigation. This is
/// deliberately omitted for anonymous sessions, which must not learn workspace
/// capabilities before authentication.
/// </summary>
public sealed record FeatureFlagsResponse(bool IngestionProposals);

namespace ItWorx.KnowledgeHub.Contracts.Auth;

/// <summary>An external sign-in provider the operator enabled (ADR-043).</summary>
/// <param name="Id">Stable provider id used in routes, e.g. <c>oidc</c>.</param>
/// <param name="DisplayName">Name shown on the sign-in button, e.g. <c>Authentik</c>.</param>
/// <param name="LoginUrl">Relative browser URL that starts the sign-in.</param>
public sealed record ExternalLoginProviderResponse(string Id, string DisplayName, string LoginUrl);

public sealed record ExternalLoginProvidersResponse(IReadOnlyList<ExternalLoginProviderResponse> Providers);

/// <summary>One provider and whether the signed-in user linked it.</summary>
public sealed record ExternalLoginLinkResponse(string Provider, string DisplayName, bool Linked);

public sealed record ExternalLoginLinksResponse(IReadOnlyList<ExternalLoginLinkResponse> Items);

/// <summary>Returned by the link-intent call. The browser navigates to
/// <paramref name="StartUrl"/> within five minutes to start the provider round trip.</summary>
public sealed record ExternalLoginLinkIntentResponse(string StartUrl);

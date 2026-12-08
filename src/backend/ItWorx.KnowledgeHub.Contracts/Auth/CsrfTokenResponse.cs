namespace ItWorx.KnowledgeHub.Contracts.Auth;

/// <summary>
/// The double-submit anti-forgery request token. The client must echo this value back
/// in the configured header (see docs/12-auth-security.md) on every cookie-authenticated
/// mutation. The matching cookie value is set separately and is not readable here.
/// </summary>
public sealed record CsrfTokenResponse(string Token, string HeaderName);

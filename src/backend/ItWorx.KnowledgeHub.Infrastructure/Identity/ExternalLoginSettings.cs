using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ItWorx.KnowledgeHub.Infrastructure.Identity;

/// <summary>
/// Operator configuration for the optional OpenID Connect sign-in (ADR-043), section
/// <c>KnowledgeHub:ExternalLogin:Oidc</c>. Read lazily from <see cref="IConfiguration"/>
/// so integration-test overrides apply. An incomplete or unsafe configuration disables
/// the feature with one logged error instead of breaking password sign-in.
/// </summary>
public sealed partial class ExternalLoginSettings
{
    /// <summary>The single supported provider id, used in routes and in
    /// <c>user_logins.login_provider</c>.</summary>
    public const string OidcProvider = "oidc";

    /// <summary>Authentication scheme name of the OpenID Connect handler.</summary>
    public const string OidcScheme = "KnowledgeHubOidc";

    /// <summary>Fixed callback path that must be registered as redirect URI at the
    /// provider: <c>{public base URL}/api/v1/auth/external/oidc/callback</c>.</summary>
    public const string CallbackPath = "/api/v1/auth/external/oidc/callback";

    private const string Section = "KnowledgeHub:ExternalLogin:Oidc";

    public ExternalLoginSettings(IConfiguration configuration, ILogger<ExternalLoginSettings> logger)
    {
        var section = configuration.GetSection(Section);
        DisplayName = string.IsNullOrWhiteSpace(section["DisplayName"]) ? "Authentik" : section["DisplayName"]!.Trim();
        RequireHttpsMetadata = !bool.TryParse(section["RequireHttpsMetadata"], out var requireHttps) || requireHttps;
        Authority = section["Authority"]?.Trim() ?? string.Empty;
        ClientId = section["ClientId"]?.Trim() ?? string.Empty;
        ClientSecret = section["ClientSecret"] ?? string.Empty;

        if (!bool.TryParse(section["Enabled"], out var enabled) || !enabled)
        {
            return;
        }

        var problem = Validate();
        if (problem is not null)
        {
            // The secret is never part of this message.
            LogDisabled(logger, problem);
            return;
        }

        Enabled = true;
    }

    public bool Enabled { get; }

    public string DisplayName { get; }

    public string Authority { get; }

    public string ClientId { get; }

    public string ClientSecret { get; }

    public bool RequireHttpsMetadata { get; }

    [LoggerMessage(Level = LogLevel.Error, Message = "Aanmelden via OpenID Connect blijft uitgeschakeld: {Problem}")]
    private static partial void LogDisabled(ILogger logger, string problem);

    private string? Validate()
    {
        if (!Uri.TryCreate(Authority, UriKind.Absolute, out var authority))
        {
            return "Authority ontbreekt of is geen absolute URL.";
        }

        if (RequireHttpsMetadata && authority.Scheme != Uri.UriSchemeHttps)
        {
            return "Authority moet https gebruiken.";
        }

        if (ClientId.Length == 0)
        {
            return "ClientId ontbreekt.";
        }

        return ClientSecret.Length == 0 ? "ClientSecret ontbreekt." : null;
    }
}

using ItWorx.KnowledgeHub.Domain.Identity;

namespace ItWorx.KnowledgeHub.Api.Authorization;

public static class ContentAccessEndpointExtensions
{
    /// <summary>Requires either the given minimum cookie-session workspace role, or a
    /// bearer service-token carrying <paramref name="scope"/> — the same endpoint and
    /// route serves both the browser SPA and scoped automation
    /// (docs/09-api-contract.md, docs/24-mcp-readiness.md).
    ///
    /// Both schemes must be listed explicitly: a policy with an explicit
    /// <c>AuthenticationSchemes</c> list re-authenticates using *only* those schemes
    /// for that check, rather than reusing whatever <c>app.UseAuthentication()</c>'s
    /// default-scheme pass already populated on <c>HttpContext.User</c> — omitting the
    /// cookie scheme here silently rejected every cookie-authenticated (browser)
    /// caller with a 401, found via a real integration test failure across the whole
    /// Automation test suite, not by inspection.</summary>
    public static TBuilder RequireContentAccess<TBuilder>(this TBuilder builder, WorkspaceRole minimumRole, string scope)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(policy => policy
            .AddAuthenticationSchemes(
                Microsoft.AspNetCore.Identity.IdentityConstants.ApplicationScheme,
                ServiceTokenAuthenticationDefaults.Scheme)
            .Requirements.Add(new ContentAccessRequirement(minimumRole, scope)));
}

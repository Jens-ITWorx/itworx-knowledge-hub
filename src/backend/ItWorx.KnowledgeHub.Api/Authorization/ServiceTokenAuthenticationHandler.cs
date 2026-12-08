using System.Security.Claims;
using System.Text.Encodings.Web;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Automation.UseCases;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace ItWorx.KnowledgeHub.Api.Authorization;

public static class ServiceTokenAuthenticationDefaults
{
    public const string Scheme = "ServiceToken";
}

/// <summary>
/// Authenticates <c>Authorization: Bearer ikh_&lt;public-id&gt;_&lt;secret&gt;</c>
/// requests against the database on every call (docs/09-api-contract.md "Service
/// account"). On success, issues a claims principal carrying the service account's ID
/// as the standard name identifier (so existing `CurrentUserId(principal)` endpoint
/// helpers keep working unmodified for audit attribution) plus one claim per granted
/// scope, checked by <see cref="ContentAccessRequirement"/>.
/// </summary>
public sealed class ServiceTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    AuthenticateServiceTokenUseCase authenticate,
    ServiceTokenFailureRateLimiter failureRateLimiter)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string ScopeClaimType = "scope";
    public const string ServiceAccountClaimType = "service_account_id";
    private const string RateLimitedItemKey = "ServiceToken.RateLimited";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("Authorization", out var authorizationHeader))
        {
            return AuthenticateResult.NoResult();
        }

        var headerValue = authorizationHeader.ToString();
        if (!headerValue.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var presentedToken = headerValue["Bearer ".Length..].Trim();
        // CancellationToken.None, not Context.RequestAborted: this call also writes
        // (MarkUsed + SaveChangesAsync) — letting an aborted-request token cancel a
        // write mid-flight risks a half-applied "last used" update, which is
        // low-value to interrupt anyway.
        var authenticated = await authenticate.ExecuteAsync(presentedToken, CancellationToken.None);
        if (authenticated is null)
        {
            var clientIp = Context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            if (!failureRateLimiter.TryAcquireOnFailure(clientIp))
            {
                Context.Items[RateLimitedItemKey] = true;
            }

            return AuthenticateResult.Fail("Invalid or revoked service-account token.");
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, authenticated.Account.Id.ToString()),
            new(ClaimTypes.Name, authenticated.Account.Name),
            new(ServiceAccountClaimType, authenticated.Account.Id.ToString())
        };
        claims.AddRange(authenticated.Token.Scopes.Select(scope => new Claim(ScopeClaimType, scope)));

        var identity = new ClaimsIdentity(claims, ServiceTokenAuthenticationDefaults.Scheme);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, ServiceTokenAuthenticationDefaults.Scheme);
        return AuthenticateResult.Success(ticket);
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        if (Context.Items.ContainsKey(RateLimitedItemKey))
        {
            Response.StatusCode = StatusCodes.Status429TooManyRequests;
            return Task.CompletedTask;
        }

        return base.HandleChallengeAsync(properties);
    }
}

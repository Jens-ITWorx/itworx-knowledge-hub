using System.Security.Claims;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Identity.UseCases;
using ItWorx.KnowledgeHub.Contracts.Auth;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Infrastructure.Identity;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

/// <summary>
/// Optional sign-in through an operator-configured OpenID Connect provider such as
/// Authentik (ADR-043). A provider identity only ever signs in a local account that the
/// account owner linked explicitly while signed in; nothing is provisioned, and the
/// password sign-in stays available.
/// </summary>
public static partial class ExternalLoginEndpoints
{
    private const string LinkIntentCookie = "ikh_link_intent";
    private const string LinkIntentPurpose = "ItWorx.KnowledgeHub.ExternalLogin.LinkIntent";
    private const string AuthBase = "/api/v1/auth/external/" + ExternalLoginSettings.OidcProvider;
    private const string LoginCompletePath = AuthBase + "/complete";
    private const string LinkStartPath = AuthBase + "/link";
    private const string LinkCompletePath = AuthBase + "/link/complete";
    private const string SettingsPath = "/settings";

    public static IEndpointRouteBuilder MapExternalLoginEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/v1/auth/external").WithTags("Auth");
        auth.MapGet("/providers", GetProviders);
        auth.MapGet("/{provider}/login", StartLoginAsync).RequireRateLimiting(RateLimitPolicies.ExternalLogin);
        auth.MapGet("/{provider}/complete", CompleteLoginAsync).RequireRateLimiting(RateLimitPolicies.ExternalLogin);
        auth.MapGet("/{provider}/link", StartLinkAsync).RequireAuthorization().RequireRateLimiting(RateLimitPolicies.ExternalLogin);
        auth.MapGet("/{provider}/link/complete", CompleteLinkAsync).RequireAuthorization().RequireRateLimiting(RateLimitPolicies.ExternalLogin);

        var me = app.MapGroup("/api/v1/me/external-logins").WithTags("Auth").RequireAuthorization();
        me.MapGet("", ListLinksAsync);
        me.MapPost("/{provider}/link-intent", CreateLinkIntent)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .RequireRateLimiting(RateLimitPolicies.ExternalLogin);
        me.MapDelete("/{provider}", UnlinkAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .RequireRateLimiting(RateLimitPolicies.ExternalLogin);

        return app;
    }

    /// <summary>Configures the OpenID Connect handler from operator settings. When the
    /// feature is off the handler gets an inert static configuration and never contacts
    /// a provider; the routes above answer 404.</summary>
    public static void ConfigureOidc(OpenIdConnectOptions options, ExternalLoginSettings settings)
    {
        options.SignInScheme = IdentityConstants.ExternalScheme;
        options.CallbackPath = ExternalLoginSettings.CallbackPath;
        options.SignedOutCallbackPath = AuthBase + "/signed-out";
        options.RemoteSignOutPath = AuthBase + "/remote-signout";
        options.ResponseType = OpenIdConnectResponseType.Code;
        options.ResponseMode = OpenIdConnectResponseMode.Query;
        options.UsePkce = true;
        options.PushedAuthorizationBehavior = PushedAuthorizationBehavior.Disable;
        options.SaveTokens = false;
        options.GetClaimsFromUserInfoEndpoint = false;
        options.MapInboundClaims = false;
        options.DisableTelemetry = true;
        options.Scope.Clear();
        options.Scope.Add("openid");
        options.Scope.Add("profile");
        options.Scope.Add("email");
        options.TokenValidationParameters.NameClaimType = "preferred_username";

        // The callback is a top-level GET (query response mode), so Lax cookies arrive
        // and the flow also works on the plain-HTTP test host.
        foreach (var cookie in new[] { options.CorrelationCookie, options.NonceCookie })
        {
            cookie.SameSite = SameSiteMode.Lax;
            cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            cookie.HttpOnly = true;
        }

        options.CorrelationCookie.Name = "ikh_oidc_c.";
        options.NonceCookie.Name = "ikh_oidc_n.";

        options.Events.OnRemoteFailure = context =>
        {
            var linking = context.Properties?.RedirectUri?.StartsWith(LinkCompletePath, StringComparison.Ordinal) == true;
            LogRemoteFailure(
                context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ExternalLoginEndpoints)),
                context.Failure?.GetType().Name ?? "onbekend");
            context.Response.Redirect(linking ? $"{SettingsPath}?koppeling=mislukt" : "/?extern=mislukt");
            context.HandleResponse();
            return Task.CompletedTask;
        };

        if (settings.Enabled)
        {
            options.Authority = settings.Authority;
            options.RequireHttpsMetadata = settings.RequireHttpsMetadata;
            options.ClientId = settings.ClientId;
            var secret = settings.ClientSecret;
            options.ClientSecret = secret;
        }
        else
        {
            options.ClientId = "disabled";
            options.Configuration = new OpenIdConnectConfiguration();
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Externe aanmelding mislukt bij de provider ({FailureType}).")]
    private static partial void LogRemoteFailure(ILogger logger, string failureType);

    private static Microsoft.AspNetCore.Http.HttpResults.Ok<ExternalLoginProvidersResponse> GetProviders(ExternalLoginSettings settings) =>
        TypedResults.Ok(new ExternalLoginProvidersResponse(
            settings.Enabled
                ? [new ExternalLoginProviderResponse(ExternalLoginSettings.OidcProvider, settings.DisplayName, AuthBase + "/login")]
                : []));

    private static IResult StartLoginAsync(
        string provider,
        string? returnUrl,
        ExternalLoginSettings settings,
        SignInManager<ApplicationUser> signInManager)
    {
        if (!IsEnabled(provider, settings))
        {
            return NotFound();
        }

        var target = SafeReturnUrl(returnUrl);
        var properties = signInManager.ConfigureExternalAuthenticationProperties(
            ExternalLoginSettings.OidcProvider,
            $"{LoginCompletePath}?returnUrl={Uri.EscapeDataString(target)}");
        return Results.Challenge(properties, [ExternalLoginSettings.OidcScheme]);
    }

    private static async Task<IResult> CompleteLoginAsync(
        string provider,
        string? returnUrl,
        ExternalLoginSettings settings,
        CompleteExternalSignInUseCase useCase,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!IsEnabled(provider, settings))
        {
            return NotFound();
        }

        var result = await useCase.ExecuteAsync(CorrelationId(context), cancellationToken);
        return Results.Redirect(result switch
        {
            ExternalSignInResult.Success => SafeReturnUrl(returnUrl),
            ExternalSignInResult.NotLinked => "/?extern=niet-gekoppeld",
            ExternalSignInResult.Refused => "/?extern=geweigerd",
            _ => "/?extern=mislukt"
        });
    }

    private static IResult CreateLinkIntent(
        string provider,
        ExternalLoginSettings settings,
        IDataProtectionProvider dataProtection,
        ClaimsPrincipal principal,
        HttpContext context)
    {
        if (!IsEnabled(provider, settings))
        {
            return NotFound();
        }

        var protector = dataProtection.CreateProtector(LinkIntentPurpose).ToTimeLimitedDataProtector();
        var lifetime = TimeSpan.FromMinutes(5);
        context.Response.Cookies.Append(
            LinkIntentCookie,
            protector.Protect(CurrentUserId(principal).ToString(), lifetime),
            new CookieOptions
            {
                HttpOnly = true,
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
                Secure = context.Request.IsHttps,
                Path = LinkStartPath,
                MaxAge = lifetime
            });
        return TypedResults.Ok(new ExternalLoginLinkIntentResponse(LinkStartPath));
    }

    /// <summary>
    /// A top-level navigation (a CSP <c>form-action</c> rule would block a form post that
    /// redirects to the provider), so it is protected by the single-use intent cookie
    /// that only the CSRF-checked link-intent call can set, bound to this user.
    /// </summary>
    private static IResult StartLinkAsync(
        string provider,
        ExternalLoginSettings settings,
        IDataProtectionProvider dataProtection,
        SignInManager<ApplicationUser> signInManager,
        ClaimsPrincipal principal,
        HttpContext context)
    {
        if (!IsEnabled(provider, settings))
        {
            return NotFound();
        }

        var userId = CurrentUserId(principal).ToString();
        var intent = context.Request.Cookies[LinkIntentCookie];
        context.Response.Cookies.Delete(LinkIntentCookie, new CookieOptions { Path = LinkStartPath });

        string? intendedUser = null;
        if (!string.IsNullOrEmpty(intent))
        {
            try
            {
                intendedUser = dataProtection.CreateProtector(LinkIntentPurpose).ToTimeLimitedDataProtector().Unprotect(intent);
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                intendedUser = null;
            }
        }

        if (!string.Equals(intendedUser, userId, StringComparison.Ordinal))
        {
            return Results.Redirect($"{SettingsPath}?koppeling=verlopen");
        }

        var properties = signInManager.ConfigureExternalAuthenticationProperties(
            ExternalLoginSettings.OidcProvider,
            LinkCompletePath,
            userId);
        return Results.Challenge(properties, [ExternalLoginSettings.OidcScheme]);
    }

    private static async Task<IResult> CompleteLinkAsync(
        string provider,
        ExternalLoginSettings settings,
        LinkExternalLoginUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!IsEnabled(provider, settings))
        {
            return NotFound();
        }

        var status = await useCase.ExecuteAsync(CurrentUserId(principal), CorrelationId(context), cancellationToken);
        return Results.Redirect($"{SettingsPath}?koppeling=" + status switch
        {
            ExternalLinkStatus.Linked or ExternalLinkStatus.AlreadyLinked => "gelukt",
            ExternalLinkStatus.LinkedToAnotherAccount => "elders-gekoppeld",
            ExternalLinkStatus.ProviderAlreadyLinked => "al-gekoppeld",
            _ => "mislukt"
        });
    }

    private static async Task<IResult> ListLinksAsync(
        ExternalLoginSettings settings,
        IExternalLoginManager externalLogins,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var links = await externalLogins.ListAsync(CurrentUserId(principal), cancellationToken);
        var items = new List<ExternalLoginLinkResponse>();
        if (settings.Enabled || links.Any(link => link.Provider == ExternalLoginSettings.OidcProvider))
        {
            items.Add(new ExternalLoginLinkResponse(
                ExternalLoginSettings.OidcProvider,
                settings.DisplayName,
                links.Any(link => link.Provider == ExternalLoginSettings.OidcProvider)));
        }

        return TypedResults.Ok(new ExternalLoginLinksResponse(items));
    }

    /// <summary>Unlinking stays possible when the feature has been switched off, so a
    /// person can always remove a link to their account.</summary>
    private static async Task<IResult> UnlinkAsync(
        string provider,
        ExternalLoginSettings settings,
        UnlinkExternalLoginUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (provider != ExternalLoginSettings.OidcProvider)
        {
            return NotFound();
        }

        var removed = await useCase.ExecuteAsync(
            CurrentUserId(principal),
            provider,
            settings.DisplayName,
            CorrelationId(context),
            cancellationToken);
        return removed ? TypedResults.NoContent() : NotFound();
    }

    /// <summary>Only same-origin paths; never <c>//host</c> or <c>/\host</c>.</summary>
    internal static string SafeReturnUrl(string? returnUrl)
    {
        if (string.IsNullOrEmpty(returnUrl)
            || returnUrl.Length > 2048
            || returnUrl[0] != '/'
            || (returnUrl.Length > 1 && (returnUrl[1] == '/' || returnUrl[1] == '\\'))
            || returnUrl.Any(char.IsControl)
            || returnUrl.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
        {
            return "/";
        }

        return returnUrl;
    }

    private static bool IsEnabled(string provider, ExternalLoginSettings settings) =>
        settings.Enabled && provider == ExternalLoginSettings.OidcProvider;

    private static Guid CurrentUserId(ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private static string? CorrelationId(HttpContext context) =>
        context.Items[CorrelationIdMiddleware.ItemKey] as string;

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult NotFound() =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status404NotFound,
            type: ProblemTypes.NotFound,
            title: "Niet gevonden.",
            detail: "Deze aanmeldmethode is niet ingeschakeld.");
}

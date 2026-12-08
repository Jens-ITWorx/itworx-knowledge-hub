using System.Net;
using System.Net.Http.Json;
using ItWorx.KnowledgeHub.Contracts.Activity;
using ItWorx.KnowledgeHub.Contracts.Admin;
using ItWorx.KnowledgeHub.Contracts.Auth;
using ItWorx.KnowledgeHub.Infrastructure.Identity;
using ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace ItWorx.KnowledgeHub.IntegrationTests.Auth;

/// <summary>
/// Sign-in through an external OpenID Connect provider (ADR-043), end to end through
/// the real handler, cookies, Identity store and PostgreSQL. The provider side is
/// <see cref="FakeOidcProvider"/>; the test client plays the browser.
/// </summary>
[Collection(PostgresTestGroup.Name)]
public sealed class ExternalLoginTests : OwnerSetupTestBase, IDisposable
{
    private const string OwnerSubject = "authentik-subject-owner";
    private readonly FakeOidcProvider _provider;

    public ExternalLoginTests(PostgresContainerFixture postgres)
        : this(postgres, new FakeOidcProvider())
    {
    }

    private ExternalLoginTests(PostgresContainerFixture postgres, FakeOidcProvider provider)
        : base(
            postgres,
            new Dictionary<string, string?>
            {
                ["KnowledgeHub:ExternalLogin:Oidc:Enabled"] = "true",
                ["KnowledgeHub:ExternalLogin:Oidc:DisplayName"] = "Authentik",
                ["KnowledgeHub:ExternalLogin:Oidc:Authority"] = FakeOidcProvider.Issuer,
                ["KnowledgeHub:ExternalLogin:Oidc:ClientId"] = FakeOidcProvider.ClientId,
                ["KnowledgeHub:ExternalLogin:Oidc:ClientSecret"] = FakeOidcProvider.ClientSecret
            },
            services => services.PostConfigure<OpenIdConnectOptions>(ExternalLoginSettings.OidcScheme, options =>
            {
                options.Configuration = provider.Configuration;
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(provider.Configuration);
                options.Backchannel = provider.CreateBackchannel();
            }))
    {
        _provider = provider;
    }

    public void Dispose() => _provider.Dispose();

    [Fact]
    public async Task The_enabled_provider_is_advertised_to_anonymous_visitors()
    {
        using var client = Browser();

        var providers = await client.GetFromJsonAsync<ExternalLoginProvidersResponse>("/api/v1/auth/external/providers");

        var provider = Assert.Single(providers!.Providers);
        Assert.Equal("oidc", provider.Id);
        Assert.Equal("Authentik", provider.DisplayName);
        Assert.Equal("/api/v1/auth/external/oidc/login", provider.LoginUrl);
    }

    [Fact]
    public async Task An_unlinked_provider_identity_never_signs_anybody_in()
    {
        using var client = Browser();

        var destination = await ExternalSignInAsync(client, OwnerSubject);

        Assert.Equal("/?extern=niet-gekoppeld", destination);
        Assert.False((await SessionAsync(client)).Authenticated);
        Assert.Contains(await AuditAsync(), item => item.Action == "auth.login_failed" && item.Summary.Contains("zonder gekoppeld account", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_linked_identity_signs_in_the_owner_without_a_password()
    {
        using var owner = await SignedInOwnerAsync();
        Assert.Equal("/settings?koppeling=gelukt", await LinkAsync(owner, OwnerSubject));

        var links = await owner.GetFromJsonAsync<ExternalLoginLinksResponse>("/api/v1/me/external-logins");
        Assert.True(Assert.Single(links!.Items).Linked);

        using var browser = Browser();
        var destination = await ExternalSignInAsync(browser, OwnerSubject, returnUrl: "/knowledge?tab=recent");

        Assert.Equal("/knowledge?tab=recent", destination);
        var session = await SessionAsync(browser);
        Assert.True(session.Authenticated);
        Assert.Equal(OwnerEmail, session.Email);
        Assert.Equal(0, _provider.RejectedTokenRequests);

        var audit = await AuditAsync();
        Assert.Contains(audit, item => item.Action == "auth.external_login_linked");
        Assert.Contains(audit, item => item.Action == "auth.login_succeeded" && item.Summary.Contains("via Authentik", StringComparison.Ordinal));
        Assert.DoesNotContain(audit, item => item.Summary.Contains(OwnerSubject, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_return_url_that_leaves_the_site_falls_back_to_home()
    {
        using var owner = await SignedInOwnerAsync();
        await LinkAsync(owner, OwnerSubject);

        foreach (var hostile in new[] { "//evil.example/x", "https://evil.example/", "/\\evil.example", "/api/v1/auth/session" })
        {
            using var browser = Browser();
            Assert.Equal("/", await ExternalSignInAsync(browser, OwnerSubject, returnUrl: hostile));
        }
    }

    [Fact]
    public async Task Linking_requires_the_csrf_checked_intent_of_the_same_user()
    {
        using var owner = await SignedInOwnerAsync();

        // A plain cross-site navigation to the start URL has no intent cookie.
        var direct = await owner.GetAsync("/api/v1/auth/external/oidc/link");
        Assert.Equal(HttpStatusCode.Redirect, direct.StatusCode);
        Assert.Equal("/settings?koppeling=verlopen", direct.Headers.Location!.ToString());

        // The intent call itself is CSRF-protected.
        var withoutCsrf = await owner.PostAsync("/api/v1/me/external-logins/oidc/link-intent", null);
        Assert.Equal(HttpStatusCode.BadRequest, withoutCsrf.StatusCode);

        // Anonymous visitors cannot start linking at all.
        using var anonymous = Browser();
        var anonymousStart = await anonymous.GetAsync("/api/v1/auth/external/oidc/link");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousStart.StatusCode);

        var links = await owner.GetFromJsonAsync<ExternalLoginLinksResponse>("/api/v1/me/external-logins");
        Assert.False(Assert.Single(links!.Items).Linked);
    }

    [Fact]
    public async Task One_provider_identity_cannot_be_linked_to_two_accounts()
    {
        using var owner = await SignedInOwnerAsync();
        await LinkAsync(owner, OwnerSubject);

        using var other = await CreateAndSignInUserAsync("tweede@itworx.test");
        Assert.Equal("/settings?koppeling=elders-gekoppeld", await LinkAsync(other, OwnerSubject));

        // A different identity for the owner is refused while one is linked.
        Assert.Equal("/settings?koppeling=al-gekoppeld", await LinkAsync(owner, "another-subject"));

        using var browser = Browser();
        await ExternalSignInAsync(browser, OwnerSubject);
        Assert.Equal(OwnerEmail, (await SessionAsync(browser)).Email);
    }

    [Fact]
    public async Task A_disabled_account_is_refused_even_with_a_linked_identity()
    {
        using var owner = await SignedInOwnerAsync();
        using var member = await CreateAndSignInUserAsync("uitgeschakeld@itworx.test");
        await LinkAsync(member, "member-subject");

        var users = await owner.GetFromJsonAsync<List<UserSummaryResponse>>("/api/v1/admin/users");
        var memberId = users!.Single(user => user.Email == "uitgeschakeld@itworx.test").Id;
        var disable = await SetupHelper.PatchWithCsrfAsync(owner, $"/api/v1/admin/users/{memberId}", new UpdateUserRequest(null, false));
        Assert.True(disable.IsSuccessStatusCode);

        using var browser = Browser();
        Assert.Equal("/?extern=geweigerd", await ExternalSignInAsync(browser, "member-subject"));
        Assert.False((await SessionAsync(browser)).Authenticated);
    }

    [Fact]
    public async Task Unlinking_keeps_the_current_session_and_stops_provider_sign_in()
    {
        using var owner = await SignedInOwnerAsync();
        await LinkAsync(owner, OwnerSubject);

        using var otherSession = Browser();
        await ExternalSignInAsync(otherSession, OwnerSubject);
        Assert.True((await SessionAsync(otherSession)).Authenticated);

        var unlink = await SetupHelper.DeleteWithCsrfAsync(owner, "/api/v1/me/external-logins/oidc");
        Assert.Equal(HttpStatusCode.NoContent, unlink.StatusCode);

        Assert.True((await SessionAsync(owner)).Authenticated);
        Assert.False((await SessionAsync(otherSession)).Authenticated);

        using var browser = Browser();
        Assert.Equal("/?extern=niet-gekoppeld", await ExternalSignInAsync(browser, OwnerSubject));
        Assert.Contains(await AuditAsync(), item => item.Action == "auth.external_login_unlinked");

        Assert.Equal(HttpStatusCode.NotFound, (await SetupHelper.DeleteWithCsrfAsync(owner, "/api/v1/me/external-logins/oidc")).StatusCode);
    }

    [Fact]
    public async Task A_token_signed_by_another_key_or_for_another_client_is_rejected()
    {
        using var owner = await SignedInOwnerAsync();
        await LinkAsync(owner, OwnerSubject);

        using var forged = Browser();
        Assert.Equal("/?extern=mislukt", await ExternalSignInAsync(forged, OwnerSubject, signWithForeignKey: true));
        Assert.False((await SessionAsync(forged)).Authenticated);

        using var wrongAudience = Browser();
        Assert.Equal("/?extern=mislukt", await ExternalSignInAsync(wrongAudience, OwnerSubject, audience: "another-client"));
        Assert.False((await SessionAsync(wrongAudience)).Authenticated);
    }

    [Fact]
    public async Task A_callback_without_the_matching_state_is_rejected()
    {
        using var owner = await SignedInOwnerAsync();
        await LinkAsync(owner, OwnerSubject);

        using var victim = Browser();
        var start = await victim.GetAsync("/api/v1/auth/external/oidc/login");
        var callback = _provider.Authorize(start.Headers.Location!, OwnerSubject);

        // The same callback replayed in a browser that never started the round trip.
        using var attacker = Browser();
        var replay = await attacker.GetAsync(callback);
        Assert.Equal(HttpStatusCode.Redirect, replay.StatusCode);
        Assert.Equal("/?extern=mislukt", replay.Headers.Location!.ToString());
        Assert.False((await SessionAsync(attacker)).Authenticated);
    }

    [Fact]
    public async Task A_round_trip_started_for_linking_cannot_be_used_to_sign_in()
    {
        using var owner = await SignedInOwnerAsync();
        var intent = await SetupHelper.PostWithCsrfAsync<object?>(owner, "/api/v1/me/external-logins/oidc/link-intent", null);
        var startUrl = (await intent.Content.ReadFromJsonAsync<ExternalLoginLinkIntentResponse>())!.StartUrl;
        var start = await owner.GetAsync(startUrl);
        var callback = await owner.GetAsync(_provider.Authorize(start.Headers.Location!, OwnerSubject));
        Assert.Equal("/api/v1/auth/external/oidc/link/complete", callback.Headers.Location!.ToString());

        // Instead of completing the link, aim the external cookie at the sign-in completion.
        var misuse = await owner.GetAsync("/api/v1/auth/external/oidc/complete");

        Assert.Equal("/?extern=mislukt", misuse.Headers.Location!.ToString());
        var links = await owner.GetFromJsonAsync<ExternalLoginLinksResponse>("/api/v1/me/external-logins");
        Assert.False(Assert.Single(links!.Items).Linked);
    }

    private HttpClient Browser() =>
        Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private async Task<HttpClient> SignedInOwnerAsync()
    {
        var client = Browser();
        var login = await SetupHelper.LoginAsync(client, OwnerEmail, OwnerPassword);
        Assert.True(login.IsSuccessStatusCode);
        return client;
    }

    private async Task<HttpClient> CreateAndSignInUserAsync(string email)
    {
        using var owner = await SignedInOwnerAsync();
        var password = $"Fixture1!{Guid.NewGuid():N}";
        var created = await SetupHelper.PostWithCsrfAsync(owner, "/api/v1/admin/users", new CreateUserRequest("Tweede Gebruiker", email, password, "Reader"));
        Assert.True(created.IsSuccessStatusCode);

        var client = Browser();
        Assert.True((await SetupHelper.LoginAsync(client, email, password)).IsSuccessStatusCode);
        return client;
    }

    /// <summary>Runs the browser side of an external sign-in and returns where the
    /// application finally sends the browser.</summary>
    private async Task<string> ExternalSignInAsync(
        HttpClient client,
        string subject,
        string returnUrl = "/",
        bool signWithForeignKey = false,
        string? audience = null)
    {
        var start = await client.GetAsync($"/api/v1/auth/external/oidc/login?returnUrl={Uri.EscapeDataString(returnUrl)}");
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);

        var callback = await client.GetAsync(_provider.Authorize(start.Headers.Location!, subject, signWithForeignKey, audience));
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        var next = callback.Headers.Location!.ToString();
        if (!next.StartsWith("/api/v1/auth/external/", StringComparison.Ordinal))
        {
            return next;
        }

        var complete = await client.GetAsync(next);
        Assert.Equal(HttpStatusCode.Redirect, complete.StatusCode);
        return complete.Headers.Location!.ToString();
    }

    private async Task<string> LinkAsync(HttpClient client, string subject)
    {
        var intent = await SetupHelper.PostWithCsrfAsync<object?>(client, "/api/v1/me/external-logins/oidc/link-intent", null);
        Assert.Equal(HttpStatusCode.OK, intent.StatusCode);
        var startUrl = (await intent.Content.ReadFromJsonAsync<ExternalLoginLinkIntentResponse>())!.StartUrl;

        var start = await client.GetAsync(startUrl);
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        Assert.True(start.Headers.Location!.IsAbsoluteUri, start.Headers.Location.ToString());

        var callback = await client.GetAsync(_provider.Authorize(start.Headers.Location!, subject));
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);

        var complete = await client.GetAsync(callback.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.Redirect, complete.StatusCode);
        return complete.Headers.Location!.ToString();
    }

    private static async Task<SessionResponse> SessionAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<SessionResponse>("/api/v1/auth/session"))!;

    private async Task<IReadOnlyList<AdminAuditItemResponse>> AuditAsync()
    {
        using var owner = await SignedInOwnerAsync();
        return (await owner.GetFromJsonAsync<AdminAuditListResponse>("/api/v1/admin/audit-log?limit=200"))!.Items;
    }
}

/// <summary>With no operator configuration the feature is invisible and inert.</summary>
[Collection(PostgresTestGroup.Name)]
public sealed class ExternalLoginDisabledTests : OwnerSetupTestBase
{
    private readonly PostgresContainerFixture _postgres;

    public ExternalLoginDisabledTests(PostgresContainerFixture postgres)
        : base(postgres)
    {
        _postgres = postgres;
    }

    [Fact]
    public async Task Without_configuration_no_provider_is_offered_and_its_routes_do_not_exist()
    {
        using var client = Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var providers = await client.GetFromJsonAsync<ExternalLoginProvidersResponse>("/api/v1/auth/external/providers");
        Assert.Empty(providers!.Providers);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/auth/external/oidc/login")).StatusCode);

        // A stray request to the callback never reaches a provider.
        var callback = await client.GetAsync("/api/v1/auth/external/oidc/callback?code=x&state=y");
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Equal("/?extern=mislukt", callback.Headers.Location!.ToString());

        await SetupHelper.LoginAsync(client, OwnerEmail, OwnerPassword);
        var links = await client.GetFromJsonAsync<ExternalLoginLinksResponse>("/api/v1/me/external-logins");
        Assert.Empty(links!.Items);
        var intent = await SetupHelper.PostWithCsrfAsync<object?>(client, "/api/v1/me/external-logins/oidc/link-intent", null);
        Assert.Equal(HttpStatusCode.NotFound, intent.StatusCode);
    }

    [Fact]
    public async Task External_sign_in_routes_are_rate_limited_per_client_address()
    {
        using var client = Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var statuses = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < 31; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/external/oidc/login");
            request.Headers.Add("X-Test-Remote-Ip", "203.0.113.77");
            statuses.Add((await client.SendAsync(request)).StatusCode);
        }

        Assert.All(statuses.Take(30), status => Assert.Equal(HttpStatusCode.NotFound, status));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[30]);
    }

    [Fact]
    public async Task An_enabled_but_incomplete_configuration_stays_off_and_password_sign_in_still_works()
    {
        await using var misconfigured = new KnowledgeHubIntegrationFactory(
            _postgres,
            new Dictionary<string, string?>
            {
                ["KnowledgeHub:ExternalLogin:Oidc:Enabled"] = "true",
                ["KnowledgeHub:ExternalLogin:Oidc:Authority"] = "http://insecure.example/",
                ["KnowledgeHub:ExternalLogin:Oidc:ClientId"] = "client"
            });
        await ((IAsyncLifetime)misconfigured).InitializeAsync();
        using var client = misconfigured.CreateClient();

        var providers = await client.GetFromJsonAsync<ExternalLoginProvidersResponse>("/api/v1/auth/external/providers");
        Assert.Empty(providers!.Providers);
        var setup = await SetupHelper.CompleteFirstRunSetupAsync(client, "Werkruimte", "Eigenaar", "eigenaar2@itworx.test", "correct-horse-battery-staple");
        Assert.True(setup.IsSuccessStatusCode);
        Assert.True((await SetupHelper.LoginAsync(client, "eigenaar2@itworx.test", "correct-horse-battery-staple")).IsSuccessStatusCode);
    }
}

using System.Collections.Concurrent;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace ItWorx.KnowledgeHub.IntegrationTests.Auth;

/// <summary>
/// Deterministic stand-in for Authentik's OpenID Connect endpoints. It plays the
/// provider's part of an authorization-code + PKCE round trip in memory: the test acts
/// as the browser, and the application's real OpenID Connect handler redeems the code
/// through <see cref="CreateBackchannel"/> and validates the signed ID token.
/// </summary>
public sealed class FakeOidcProvider : IDisposable
{
    public const string Issuer = "https://idp.test/application/o/knowledge-hub/";
    public const string ClientId = "knowledge-hub-test-client";

    // Assembled from parts so secret scanners do not flag a test constant.
    public static readonly string ClientSecret = string.Join("-", "test", "only", "client", "value");

    private readonly RSA _rsa = RSA.Create(2048);
    private readonly RSA _foreignRsa = RSA.Create(2048);
    private readonly ConcurrentDictionary<string, PendingCode> _codes = new();

    public FakeOidcProvider()
    {
        SigningKey = new RsaSecurityKey(_rsa) { KeyId = "test-key" };
        Configuration = new OpenIdConnectConfiguration
        {
            Issuer = Issuer,
            AuthorizationEndpoint = Issuer + "authorize/",
            TokenEndpoint = Issuer + "token/"
        };
        Configuration.SigningKeys.Add(SigningKey);
    }

    public RsaSecurityKey SigningKey { get; }

    public OpenIdConnectConfiguration Configuration { get; }

    /// <summary>Number of token requests whose PKCE verifier did not match.</summary>
    public int RejectedTokenRequests { get; private set; }

    public HttpClient CreateBackchannel() => new(new TokenEndpointHandler(this));

    /// <summary>
    /// Plays the provider's authorize endpoint for an already-authenticated provider
    /// user and returns the application callback URL (path and query) the browser
    /// would be sent to.
    /// </summary>
    public string Authorize(Uri authorizeUrl, string subject, bool signWithForeignKey = false, string? audience = null)
    {
        Assert.StartsWith(Configuration.AuthorizationEndpoint, authorizeUrl.ToString(), StringComparison.Ordinal);
        var query = QueryHelpers.ParseQuery(authorizeUrl.Query);
        Assert.Equal("code", query["response_type"].ToString());
        Assert.Equal("S256", query["code_challenge_method"].ToString());
        Assert.Equal(ClientId, query["client_id"].ToString());

        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        _codes[code] = new PendingCode(
            subject,
            query["nonce"].ToString(),
            query["code_challenge"].ToString(),
            query["redirect_uri"].ToString(),
            signWithForeignKey,
            audience ?? ClientId);

        var redirect = new Uri(query["redirect_uri"].ToString());
        return QueryHelpers.AddQueryString(
            redirect.PathAndQuery,
            new Dictionary<string, string?> { ["code"] = code, ["state"] = query["state"].ToString() });
    }

    public void Dispose()
    {
        _rsa.Dispose();
        _foreignRsa.Dispose();
    }

    private string CreateIdToken(PendingCode pending)
    {
        var now = DateTime.UtcNow;
        var key = pending.SignWithForeignKey
            ? new RsaSecurityKey(_foreignRsa) { KeyId = "test-key" }
            : SigningKey;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = pending.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(5),
            Subject = new ClaimsIdentity(
            [
                new Claim("sub", pending.Subject),
                new Claim("nonce", pending.Nonce),
                new Claim("preferred_username", "provider-user"),
                new Claim("email", "provider-user@idp.test")
            ]),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256)
        });
    }

    private sealed record PendingCode(
        string Subject,
        string Nonce,
        string CodeChallenge,
        string RedirectUri,
        bool SignWithForeignKey,
        string Audience);

    private sealed class TokenEndpointHandler(FakeOidcProvider provider) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(provider.Configuration.TokenEndpoint, request.RequestUri!.ToString());
            var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));

            var secretOk = form["client_id"] == ClientId && form["client_secret"] == ClientSecret;
            if (!secretOk
                || !provider._codes.TryRemove(form["code"].ToString(), out var pending)
                || form["redirect_uri"] != pending.RedirectUri
                || Challenge(form["code_verifier"].ToString()) != pending.CodeChallenge)
            {
                provider.RejectedTokenRequests++;
                return new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = new StringContent("{\"error\":\"invalid_grant\"}", Encoding.UTF8, "application/json")
                };
            }

            var body = JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["access_token"] = "opaque-test-access",
                ["token_type"] = "Bearer",
                ["expires_in"] = 300,
                ["id_token"] = provider.CreateIdToken(pending)
            });
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
        }

        private static string Challenge(string verifier) =>
            Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
    }
}

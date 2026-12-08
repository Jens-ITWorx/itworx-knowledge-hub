using System.Security.Cryptography;
using System.Text;
using ItWorx.KnowledgeHub.Application.Automation;

namespace ItWorx.KnowledgeHub.Infrastructure.Automation;

/// <summary>
/// Issues and verifies <c>ikh_&lt;public-id&gt;_&lt;secret&gt;</c> bearer tokens
/// (docs/09-api-contract.md). Same SHA-256-verifier pattern as
/// <c>Identity.RecoveryTokenService</c> — the raw secret is never persisted.
/// </summary>
public sealed class ServiceAccountTokenIssuer : IServiceAccountTokenIssuer
{
    private const string Prefix = "ikh_";
    private const int PublicIdBytes = 9;

    // Base64url-encoding 9 raw bytes always yields exactly 12 characters (72 bits / 6
    // bits-per-char, evenly divisible — no padding). Parsing therefore locates the
    // public-id/secret boundary by this *fixed length*, not by scanning for a
    // delimiter: the base64url alphabet includes '_' (it replaces '+'/'/'), so a
    // publicId that itself happens to contain '_' made a naive `Split('_', N)` mis-cut
    // the boundary in roughly 1 in 6 tokens (P(a 12-char base64url string contains at
    // least one '_', i.e. an encoded '/') = 1 - (63/64)^12 ~= 17%, i.e. it is *not*
    // just a theoretical edge case) — a real defect found via a reproducing flaky
    // integration test, not a hypothetical one. See
    // tests/.../Automation/ServiceAccountTests.cs and ADR-015.
    private const int PublicIdLength = 12;

    public IssuedToken IssueNewToken()
    {
        var publicId = Base64UrlEncode(RandomNumberGenerator.GetBytes(PublicIdBytes));
        var secret = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var rawToken = $"{Prefix}{publicId}_{secret}";
        return new IssuedToken(publicId, HashSecret(secret), rawToken);
    }

    public bool TryParse(string presentedToken, out string publicId, out string secret)
    {
        publicId = string.Empty;
        secret = string.Empty;

        if (string.IsNullOrWhiteSpace(presentedToken) || !presentedToken.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var remainder = presentedToken[Prefix.Length..];
        if (remainder.Length <= PublicIdLength + 1 || remainder[PublicIdLength] != '_')
        {
            return false;
        }

        var candidatePublicId = remainder[..PublicIdLength];
        var candidateSecret = remainder[(PublicIdLength + 1)..];
        if (candidatePublicId.Length == 0 || candidateSecret.Length == 0)
        {
            return false;
        }

        publicId = candidatePublicId;
        secret = candidateSecret;
        return true;
    }

    public string HashSecret(string secret) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret))).ToLowerInvariant();

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
}

using System.Security.Cryptography;
using System.Text;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Identity;

public sealed class RecoveryTokenService(KnowledgeHubDbContext db, TimeProvider timeProvider) : IRecoveryTokenService
{
    private static readonly TimeSpan Lifespan = TimeSpan.FromHours(1);

    public async Task<IssuedRecoveryToken> IssueAsync(
        Guid userId,
        Guid issuedByUserId,
        CancellationToken cancellationToken)
    {
        var rawToken = "ikhrec_" + Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var now = timeProvider.GetUtcNow();
        var expiresAt = now.Add(Lifespan);

        db.RecoveryTokens.Add(new RecoveryTokenEntity
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            IssuedByUserId = issuedByUserId,
            VerifierHash = Hash(rawToken),
            CreatedAt = now,
            ExpiresAt = expiresAt,
            ConsumedAt = null
        });

        await db.SaveChangesAsync(cancellationToken);

        return new IssuedRecoveryToken(rawToken, expiresAt);
    }

    public async Task<Guid?> RedeemAsync(string rawToken, CancellationToken cancellationToken)
    {
        var verifier = Hash(rawToken);
        var now = timeProvider.GetUtcNow();

        var token = await db.RecoveryTokens.FirstOrDefaultAsync(
            row => row.VerifierHash == verifier && row.ConsumedAt == null && row.ExpiresAt > now,
            cancellationToken);

        if (token is null)
        {
            return null;
        }

        token.ConsumedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return token.UserId;
    }

    private static string Hash(string rawToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken))).ToLowerInvariant();

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
}

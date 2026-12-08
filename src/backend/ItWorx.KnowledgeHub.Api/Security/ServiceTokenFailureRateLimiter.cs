using System.Threading.RateLimiting;

namespace ItWorx.KnowledgeHub.Api.Security;

/// <summary>
/// A dedicated, isolated rate-limit policy for service-token authentication failures
/// (docs/09-api-contract.md "Rate limits": "service-token authentication failures" is
/// its own named policy, separate from the general API limit) — keyed per client IP so
/// one caller repeatedly presenting an invalid/revoked token cannot exhaust a shared
/// budget for every other legitimate caller.
/// </summary>
public sealed class ServiceTokenFailureRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(
        clientIp => RateLimitPartition.GetFixedWindowLimiter(
            clientIp,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    public bool TryAcquireOnFailure(string clientIp) => _limiter.AttemptAcquire(clientIp).IsAcquired;

    public void Dispose() => _limiter.Dispose();
}

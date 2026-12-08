using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ItWorx.KnowledgeHub.Infrastructure.Operations;

/// <summary>Readiness check (docs/19-observability.md "/health/ready"): the database
/// must be reachable AND fully migrated — a reachable-but-behind-schema database is
/// not ready either, since request handlers assume the current model shape.</summary>
public sealed class DatabaseHealthCheck(KnowledgeHubDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!await db.Database.CanConnectAsync(cancellationToken))
        {
            return HealthCheckResult.Unhealthy("Database niet bereikbaar.");
        }

        var pending = await db.Database.GetPendingMigrationsAsync(cancellationToken);
        if (pending.Any())
        {
            return HealthCheckResult.Unhealthy("Database heeft nog niet-toegepaste migraties.");
        }

        return HealthCheckResult.Healthy();
    }
}

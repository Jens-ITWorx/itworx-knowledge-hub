using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ItWorx.KnowledgeHub.Infrastructure.Operations;

/// <summary>Readiness check (docs/19-observability.md "/health/ready": "writable
/// required storage; data-protection key access"). Attempts a real small write+delete
/// against every configured persistent path rather than only checking
/// <see cref="Directory.Exists"/>, since a read-only-mounted or permission-mismatched
/// volume still "exists".</summary>
public sealed class StorageHealthCheck(IConfiguration configuration) : IHealthCheck
{
    private static readonly string[] PathKeys =
    [
        "KnowledgeHub:Paths:Data",
        "KnowledgeHub:Paths:Attachments",
        "KnowledgeHub:Paths:Imports",
        "KnowledgeHub:Paths:Exports",
        "KnowledgeHub:Paths:Backups",
        "KnowledgeHub:Paths:Keys"
    ];

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        foreach (var key in PathKeys)
        {
            var path = configuration[key];
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            try
            {
                Directory.CreateDirectory(path);
                var probePath = Path.Combine(path, $".health-probe-{Environment.ProcessId}");
                File.WriteAllBytes(probePath, [1]);
                File.Delete(probePath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // The configuration key name is safe to report (it never contains a
                // real filesystem path); the exception message is intentionally
                // discarded to avoid leaking a private host path in the response
                // (CLAUDE.md API rules: "Do not leak private filesystem paths").
                return Task.FromResult(HealthCheckResult.Unhealthy($"Opslag niet beschrijfbaar: {key}."));
            }
        }

        return Task.FromResult(HealthCheckResult.Healthy());
    }
}

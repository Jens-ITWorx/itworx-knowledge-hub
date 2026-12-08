namespace ItWorx.KnowledgeHub.Application.Knowledge;

/// <summary>Configurable lifetime for a staged page-creation session
/// (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md), read from
/// <c>KnowledgeHub:Knowledge:StagingSessionLifetimeHours</c> (default 24h) — bound by
/// Infrastructure's DI registration, never read directly from <c>IConfiguration</c>
/// here to respect the Application/Infrastructure boundary.</summary>
public sealed class PageCreationSessionOptions
{
    public TimeSpan Lifespan { get; init; } = TimeSpan.FromHours(24);
}

/// <summary>Configuration for the background worker that reclaims expired, still-open
/// staging sessions (docs/adr/ADR-029-v2-r5-final-hardening.md) — read from
/// <c>KnowledgeHub:Knowledge:StagingCleanup:*</c>.</summary>
public sealed class StagingSessionCleanupOptions
{
    public bool Enabled { get; init; } = true;

    public TimeSpan Interval { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>Bounds a single cleanup pass so it can never hold a long-running
    /// database scan/lock, even if a huge number of sessions have expired at once
    /// (e.g. after the worker was down for a while) — the next tick simply continues.</summary>
    public int BatchSize { get; init; } = 200;
}

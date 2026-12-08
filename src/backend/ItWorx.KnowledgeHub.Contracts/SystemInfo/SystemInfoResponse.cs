namespace ItWorx.KnowledgeHub.Contracts.SystemInfo;

public sealed record SystemInfoResponse(
    string Product,
    string Version,
    string Commit,
    string SchemaVersion,
    string Environment,
    string PrimaryLocale,
    string TimeZone,
    long UptimeSeconds,
    ReleaseIdentity Release);

/// <summary>The canonical, machine-readable release identity
/// (docs/adr/ADR-029-v2-r5-final-hardening.md, brief Phase 9) — read from
/// `release-manifest.json`, written at build time by
/// `scripts/generate-release-manifest.mjs` and baked into the image, enriched at
/// startup with the one field only the running instance itself can know
/// (<see cref="DatabaseMigrationRange"/>). Every field below is honestly nullable: a
/// value the source that produced it did not actually know is never guessed or
/// fabricated.</summary>
public sealed record ReleaseIdentity(
    string? SemanticVersion,
    string? ReleaseTag,
    string? SourceCommit,
    string? ImageRepository,
    string? ImageTag,
    string? ImageId,
    string? ImageDigest,
    DateTimeOffset? BuildTimestamp,
    DateTimeOffset? DeploymentTimestamp,
    string? OpenApiVersion,
    string? OpenApiHash,
    string? FrontendBuildHash,
    string? DatabaseMigrationRange,
    string? InventorySnapshotId,
    string? BackupId);

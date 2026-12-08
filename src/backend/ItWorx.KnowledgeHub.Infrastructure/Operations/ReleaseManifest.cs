using System.Text.Json;
using System.Text.Json.Serialization;

namespace ItWorx.KnowledgeHub.Infrastructure.Operations;

/// <summary>Deserialized shape of `release-manifest.json`
/// (`scripts/generate-release-manifest.mjs`, docs/adr/ADR-029-v2-r5-final-hardening.md).
/// Every field is nullable — the generator itself never fabricates a value it does not
/// actually know, and neither does this reader.</summary>
public sealed record ReleaseManifestFile(
    [property: JsonPropertyName("semanticVersion")] string? SemanticVersion,
    [property: JsonPropertyName("releaseTag")] string? ReleaseTag,
    [property: JsonPropertyName("sourceCommit")] string? SourceCommit,
    [property: JsonPropertyName("imageRepository")] string? ImageRepository,
    [property: JsonPropertyName("imageTag")] string? ImageTag,
    [property: JsonPropertyName("imageId")] string? ImageId,
    [property: JsonPropertyName("imageDigest")] string? ImageDigest,
    [property: JsonPropertyName("buildTimestamp")] DateTimeOffset? BuildTimestamp,
    [property: JsonPropertyName("deploymentTimestamp")] DateTimeOffset? DeploymentTimestamp,
    [property: JsonPropertyName("openApiVersion")] string? OpenApiVersion,
    [property: JsonPropertyName("openApiHash")] string? OpenApiHash,
    [property: JsonPropertyName("frontendBuildHash")] string? FrontendBuildHash,
    [property: JsonPropertyName("inventorySnapshotId")] string? InventorySnapshotId,
    [property: JsonPropertyName("backupId")] string? BackupId);

/// <summary>Reads the build-time-generated release manifest, if present, exactly once
/// (the file never changes for the lifetime of a running process — it was baked into
/// the image at build time). Missing/unreadable is a normal, expected state in local
/// development (no manifest file exists there) — never an error, just an all-null
/// result.</summary>
public sealed class ReleaseManifestReader(string manifestPath)
{
    private readonly Lazy<ReleaseManifestFile?> manifest = new(() => Load(manifestPath));

    public ReleaseManifestFile? Read() => manifest.Value;

    private static ReleaseManifestFile? Load(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<ReleaseManifestFile>(json);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // A corrupt/unreadable manifest must never crash startup or break
            // /api/v1/system/info — it degrades to the same all-null state as "no
            // manifest file at all".
            return null;
        }
    }
}

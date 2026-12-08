namespace ItWorx.KnowledgeHub.Domain.Infrastructure;

/// <summary>
/// Immutable provenance record for one sanitized, read-only infrastructure scan.
/// Its source hash makes retries idempotent without storing raw Docker output or secrets.
/// </summary>
public sealed class InventorySnapshot
{
    private InventorySnapshot()
    {
    }

    private InventorySnapshot(
        Guid id,
        Guid workspaceId,
        string sourceKey,
        string sourceHash,
        DateTimeOffset capturedAt,
        DateTimeOffset importedAt,
        int hostCount,
        int serviceCount)
    {
        Id = id;
        WorkspaceId = workspaceId;
        SourceKey = sourceKey;
        SourceHash = sourceHash;
        CapturedAt = capturedAt;
        ImportedAt = importedAt;
        HostCount = hostCount;
        ServiceCount = serviceCount;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public string SourceKey { get; private set; } = string.Empty;

    public string SourceHash { get; private set; } = string.Empty;

    public DateTimeOffset CapturedAt { get; private set; }

    public DateTimeOffset ImportedAt { get; private set; }

    public int HostCount { get; private set; }

    public int ServiceCount { get; private set; }

    public static InventorySnapshot Create(
        Guid workspaceId,
        string sourceKey,
        string sourceHash,
        DateTimeOffset capturedAt,
        DateTimeOffset importedAt,
        int hostCount,
        int serviceCount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceHash);

        if (capturedAt > importedAt.AddMinutes(5))
        {
            throw new ArgumentOutOfRangeException(nameof(capturedAt), "Capture time cannot be in the future.");
        }

        return new InventorySnapshot(
            Guid.NewGuid(), workspaceId, sourceKey.Trim(), sourceHash.Trim().ToLowerInvariant(),
            capturedAt, importedAt, Math.Max(0, hostCount), Math.Max(0, serviceCount));
    }
}

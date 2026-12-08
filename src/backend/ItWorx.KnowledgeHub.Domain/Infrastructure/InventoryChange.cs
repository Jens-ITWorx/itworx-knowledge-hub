namespace ItWorx.KnowledgeHub.Domain.Infrastructure;

/// <summary>
/// Secret-free change ledger for inventory review. It records which fields changed,
/// not their potentially sensitive raw values.
/// </summary>
public sealed class InventoryChange
{
    private InventoryChange()
    {
    }

    public Guid Id { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid SnapshotId { get; private set; }
    public InfrastructureObjectKind TargetKind { get; private set; }
    public Guid TargetId { get; private set; }
    public string SourceKey { get; private set; } = string.Empty;
    public InventoryChangeKind ChangeKind { get; private set; }
    public string[] ChangedFieldsValue { get; private set; } = [];
    public DateTimeOffset RecordedAt { get; private set; }

    public IReadOnlyList<string> ChangedFields => ChangedFieldsValue;

    public static InventoryChange Create(
        Guid workspaceId, Guid snapshotId, InfrastructureObjectKind targetKind, Guid targetId,
        string sourceKey, InventoryChangeKind changeKind, IEnumerable<string> changedFields, DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            SnapshotId = snapshotId,
            TargetKind = targetKind,
            TargetId = targetId,
            SourceKey = sourceKey.Trim(),
            ChangeKind = changeKind,
            ChangedFieldsValue = changedFields.Distinct(StringComparer.Ordinal).OrderBy(field => field, StringComparer.Ordinal).ToArray(),
            RecordedAt = now
        };
}

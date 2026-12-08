namespace ItWorx.KnowledgeHub.Domain.Infrastructure;

/// <summary>
/// Human-authored context for an infrastructure object. Inventory sync never mutates
/// this aggregate; normal editor actions use optimistic concurrency instead.
/// </summary>
public sealed class EditorialProfile
{
    private EditorialProfile()
    {
    }

    public Guid Id { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public InfrastructureObjectKind TargetKind { get; private set; }
    public Guid TargetId { get; private set; }
    public string DisplayName { get; private set; } = string.Empty;
    public string Summary { get; private set; } = string.Empty;
    public string Category { get; private set; } = string.Empty;
    public string Purpose { get; private set; } = string.Empty;
    public Guid? OwnerId { get; private set; }
    public Guid? ProjectId { get; private set; }
    public string RepositoryUrl { get; private set; } = string.Empty;
    public string LiveUrl { get; private set; } = string.Empty;
    public string BackupStatus { get; private set; } = string.Empty;
    public string MonitoringUrl { get; private set; } = string.Empty;
    public string MaintenanceNotes { get; private set; } = string.Empty;
    public string KnownRisks { get; private set; } = string.Empty;
    public string UpdateProcedure { get; private set; } = string.Empty;
    public string RollbackProcedure { get; private set; } = string.Empty;
    public string[] TagsValue { get; private set; } = [];
    public bool IsFavorite { get; private set; }
    public bool IsHidden { get; private set; }
    public bool IsArchived { get; private set; }
    public Guid UpdatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<string> Tags => TagsValue;

    public static EditorialProfile Create(Guid workspaceId, InfrastructureObjectKind targetKind, Guid targetId, Guid actorId, DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            TargetKind = targetKind,
            TargetId = targetId,
            UpdatedBy = actorId,
            CreatedAt = now,
            UpdatedAt = now
        };

    public void Update(
        string? displayName, string? summary, string? category, string? purpose, Guid? ownerId, Guid? projectId,
        string? repositoryUrl, string? liveUrl, string? backupStatus, string? monitoringUrl,
        string? maintenanceNotes, string? knownRisks, string? updateProcedure, string? rollbackProcedure,
        IEnumerable<string>? tags, bool isFavorite, bool isHidden, bool isArchived, Guid actorId, DateTimeOffset now)
    {
        DisplayName = displayName?.Trim() ?? string.Empty;
        Summary = summary?.Trim() ?? string.Empty;
        Category = category?.Trim() ?? string.Empty;
        Purpose = purpose?.Trim() ?? string.Empty;
        OwnerId = ownerId;
        ProjectId = projectId;
        RepositoryUrl = repositoryUrl?.Trim() ?? string.Empty;
        LiveUrl = liveUrl?.Trim() ?? string.Empty;
        BackupStatus = backupStatus?.Trim() ?? string.Empty;
        MonitoringUrl = monitoringUrl?.Trim() ?? string.Empty;
        MaintenanceNotes = maintenanceNotes ?? string.Empty;
        KnownRisks = knownRisks ?? string.Empty;
        UpdateProcedure = updateProcedure ?? string.Empty;
        RollbackProcedure = rollbackProcedure ?? string.Empty;
        TagsValue = NormalizeTags(tags ?? []);
        IsFavorite = isFavorite;
        IsHidden = isHidden;
        IsArchived = isArchived;
        UpdatedBy = actorId;
        UpdatedAt = now;
    }

    private static string[] NormalizeTags(IEnumerable<string> tags) =>
        tags.Select(tag => tag.Trim())
            .Where(tag => tag.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(25)
            .Select(tag => tag.Length <= 64 ? tag : tag[..64])
            .ToArray();
}

/// <summary>A field-level correction layered over source-managed facts.</summary>
public sealed class ManualOverride
{
    private ManualOverride()
    {
    }

    public Guid Id { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public InfrastructureObjectKind TargetKind { get; private set; }
    public Guid TargetId { get; private set; }
    public string FieldName { get; private set; } = string.Empty;
    public string ValueJson { get; private set; } = string.Empty;
    public string Reason { get; private set; } = string.Empty;
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ManualOverride Create(
        Guid workspaceId, InfrastructureObjectKind targetKind, Guid targetId, string fieldName,
        string valueJson, string? reason, Guid actorId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldName);
        ArgumentException.ThrowIfNullOrWhiteSpace(valueJson);
        return new ManualOverride
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            TargetKind = targetKind,
            TargetId = targetId,
            FieldName = fieldName.Trim(),
            ValueJson = valueJson.Trim(),
            Reason = reason?.Trim() ?? string.Empty,
            CreatedBy = actorId,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void Replace(string valueJson, string? reason, Guid actorId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(valueJson);
        ValueJson = valueJson.Trim();
        Reason = reason?.Trim() ?? string.Empty;
        CreatedBy = actorId;
        UpdatedAt = now;
    }
}

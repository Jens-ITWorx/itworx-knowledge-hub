using System.Text.Json;

namespace ItWorx.KnowledgeHub.Contracts.Infrastructure;

public sealed record InventorySnapshotSummary(
    Guid Id, string SourceKey, string SourceHash, DateTimeOffset CapturedAt, DateTimeOffset ImportedAt,
    int HostCount, int ServiceCount);

public sealed record InfrastructureHostSummary(
    Guid Id, string SourceKey, string Hostname, string OperatingSystem, string KernelVersion,
    string Architecture, int LogicalCpuCount, long TotalMemoryBytes, string Presence, DateTimeOffset LastSeenAt);

public sealed record InfrastructureOverviewResponse(
    InventorySnapshotSummary? LatestSnapshot,
    IReadOnlyList<InfrastructureHostSummary> Hosts,
    int ServiceCount,
    int ProposedServiceCount,
    int MissingServiceCount,
    int UnhealthyServiceCount,
    int UnprotectedServiceCount);

public sealed record InventoryChangeResponse(
    Guid Id, Guid SnapshotId, string TargetKind, Guid TargetId, string SourceKey,
    string ChangeKind, IReadOnlyList<string> ChangedFields, DateTimeOffset RecordedAt);

public sealed record FactProvenance(
    string SourceKey, string Confidence, Guid LastSnapshotId, DateTimeOffset ObservedAt);

public sealed record EditorialProfileResponse(
    Guid Id, string DisplayName, string Summary, string Category, string Purpose, Guid? OwnerId, Guid? ProjectId,
    string RepositoryUrl, string LiveUrl, string BackupStatus, string MonitoringUrl, string MaintenanceNotes,
    string KnownRisks, string UpdateProcedure, string RollbackProcedure, IReadOnlyList<string> Tags,
    bool IsFavorite, bool IsHidden, bool IsArchived, DateTimeOffset UpdatedAt, string ETag);

public sealed record ManualOverrideResponse(
    Guid Id, string FieldName, JsonElement Value, string Reason, Guid CreatedBy, DateTimeOffset UpdatedAt);

public sealed record InfrastructureServiceSummary(
    Guid Id, string SourceKey, string Name, string DetectedName, string Category, string Summary,
    string RuntimeKind, string RuntimeStatus, string Health, string Presence, string Confidence,
    string ImageReference, Guid? ProjectId, string? ProjectName, string BackupStatus, string? PrimaryEndpointUrl,
    bool IsFavorite, bool IsHidden, int ComponentCount, int EndpointCount,
    int VolumeCount, int DatabaseCount, DateTimeOffset LastSeenAt);

/// <summary>Cursor-paginated envelope for `GET /infrastructure/services` (V2-R2,
/// docs/adr/ADR-026-v2-r2-infrastructure-scale-and-sync-durability.md) — matches the
/// established `{ items, nextCursor }` shape already used by
/// <c>PageChildrenResponse</c>/<c>ProjectListResponse</c>. Breaking change from the
/// prior bare-array response; see the ADR for the migration note.</summary>
public sealed record InfrastructureServiceListResponse(
    IReadOnlyList<InfrastructureServiceSummary> Items, string? NextCursor, int TotalCount);

public sealed record ServiceComponentResponse(
    Guid Id, string Name, string Kind, string RuntimeId, string Status, string ImageReference, FactProvenance Provenance);

public sealed record InfrastructureEndpointResponse(
    Guid Id, string Scheme, string Host, int? PublishedPort, int? TargetPort, string Url, bool IsPublic, FactProvenance Provenance);

public sealed record InfrastructureNetworkResponse(
    Guid Id, string Name, string Driver, string Scope, bool Internal, FactProvenance Provenance);

public sealed record InfrastructureVolumeResponse(
    Guid Id, string Name, string MountPath, string StorageClass, bool ReadOnly, long? SizeBytes, FactProvenance Provenance);

public sealed record InfrastructureStorageRow(
    Guid Id, Guid ServiceId, string ServiceName, string Name, string MountPath, string StorageClass,
    bool ReadOnly, long? SizeBytes, FactProvenance Provenance);

/// <summary>Cursor-paginated envelope for `GET /infrastructure/storage` (V2-R5,
/// docs/adr/ADR-029-v2-r5-final-hardening.md) — matches the established
/// `{ items, nextCursor }` shape already used by
/// `InfrastructureServiceListResponse`/`PageChildrenResponse`. Breaking change from the
/// prior bare-array response.</summary>
public sealed record InfrastructureStorageListResponse(IReadOnlyList<InfrastructureStorageRow> Items, string? NextCursor);

public sealed record InfrastructureDatabaseResponse(
    Guid Id, string Name, string Engine, string Version, string Host, int? Port, bool HostPortPublished, FactProvenance Provenance);

public sealed record ServiceDependencyResponse(
    Guid Id, Guid? DependsOnServiceId, string DependsOnSourceKey, string Kind, FactProvenance Provenance);

public sealed record HealthObservationResponse(
    Guid Id, string State, string CheckKind, int? ResponseTimeMilliseconds, FactProvenance Provenance);

public sealed record DeploymentReferenceResponse(
    Guid Id, string RepositoryUrl, string Commit, string ImageReference, string ImageDigest,
    DateTimeOffset? DeployedAt, FactProvenance Provenance);

public sealed record BackupCoverageResponse(
    Guid Id, string Method, string Schedule, DateTimeOffset? LastSuccessfulAt, bool RestoreTested, FactProvenance Provenance);

public sealed record InfrastructureServiceDetail(
    InfrastructureServiceSummary Service,
    EditorialProfileResponse? EditorialProfile,
    string EditorialETag,
    IReadOnlyList<ManualOverrideResponse> Overrides,
    IReadOnlyList<ServiceComponentResponse> Components,
    IReadOnlyList<InfrastructureEndpointResponse> Endpoints,
    IReadOnlyList<InfrastructureNetworkResponse> Networks,
    IReadOnlyList<InfrastructureVolumeResponse> Volumes,
    IReadOnlyList<InfrastructureDatabaseResponse> Databases,
    IReadOnlyList<ServiceDependencyResponse> Dependencies,
    IReadOnlyList<HealthObservationResponse> HealthObservations,
    IReadOnlyList<DeploymentReferenceResponse> Deployments,
    IReadOnlyList<BackupCoverageResponse> Backups);

public sealed record UpdateEditorialProfileRequest(
    string? DisplayName, string? Summary, string? Category, string? Purpose, Guid? OwnerId, Guid? ProjectId,
    string? RepositoryUrl, string? LiveUrl, string? BackupStatus, string? MonitoringUrl,
    string? MaintenanceNotes, string? KnownRisks, string? UpdateProcedure, string? RollbackProcedure,
    IReadOnlyList<string>? Tags, bool IsFavorite, bool IsHidden, bool IsArchived);

public sealed record SetManualOverrideRequest(string FieldName, JsonElement Value, string? Reason);

/// <summary>The generic, target-kind-explicit sibling of
/// <see cref="SetManualOverrideRequest"/> — used by `POST /infrastructure/overrides`
/// (V2-R5, docs/adr/ADR-029-v2-r5-final-hardening.md) to correct a fact for any
/// <c>InfrastructureObjectKind</c> (Host, Network, Volume, Database, Endpoint,
/// Component, Deployment, Backup), not only a Service via its own nested route.
/// <paramref name="TargetKind"/> is the enum's string name (e.g. "Host", "Volume").
/// </summary>
public sealed record SetInfrastructureOverrideRequest(
    string TargetKind, Guid TargetId, string FieldName, JsonElement Value, string? Reason);

public sealed record ManualOverrideFieldCatalogEntry(
    string FieldName, string DisplayLabel, string ValueKind, int MaxStringLength, IReadOnlyList<string>? AllowedEnumValues);

public sealed record ManualOverrideFieldCatalogResponse(string TargetKind, IReadOnlyList<ManualOverrideFieldCatalogEntry> Fields);

public sealed record ReviewInfrastructureServiceRequest(string Decision, string? Reason);

public sealed record ReviewInfrastructureServiceResponse(Guid ServiceId, string Presence);

public sealed record InventoryHostRequest(
    string SourceKey, string Hostname, string? OperatingSystem, string? KernelVersion,
    string? Architecture, int LogicalCpuCount, long TotalMemoryBytes);

public sealed record InventoryComponentRequest(
    string SourceKey, string Name, string? Kind, string? RuntimeId, string? Status, string? ImageReference, string Confidence);

public sealed record InventoryEndpointRequest(
    string SourceKey, string? Scheme, string? Host, int? PublishedPort, int? TargetPort, string? Url, bool IsPublic, string Confidence);

public sealed record InventoryNetworkRequest(
    string SourceKey, string Name, string? Driver, string? Scope, bool Internal, string Confidence);

public sealed record InventoryVolumeRequest(
    string SourceKey, string Name, string? MountPath, string? StorageClass, bool ReadOnly, long? SizeBytes, string Confidence);

public sealed record InventoryDatabaseRequest(
    string SourceKey, string Name, string? Engine, string? Version, string? Host, int? Port, bool HostPortPublished, string Confidence);

public sealed record InventoryDependencyRequest(
    string SourceKey, string DependsOnSourceKey, string? Kind, string Confidence);

public sealed record InventoryHealthRequest(
    string SourceKey, string State, string? CheckKind, int? ResponseTimeMilliseconds, string Confidence);

public sealed record InventoryDeploymentRequest(
    string SourceKey, string? RepositoryUrl, string? Commit, string? ImageReference, string? ImageDigest,
    DateTimeOffset? DeployedAt, string Confidence);

public sealed record InventoryBackupRequest(
    string SourceKey, string? Method, string? Schedule, DateTimeOffset? LastSuccessfulAt, bool RestoreTested, string Confidence);

public sealed record InventoryServiceRequest(
    string SourceKey, string? HostSourceKey, string DetectedName, string? RuntimeKind, string? RuntimeStatus,
    string Health, string? ImageReference, string? ImageDigest, string? RuntimeUser,
    bool ReadOnlyRootFilesystem, bool NoNewPrivileges, bool Privileged, string Confidence,
    IReadOnlyList<InventoryComponentRequest>? Components, IReadOnlyList<InventoryEndpointRequest>? Endpoints,
    IReadOnlyList<InventoryNetworkRequest>? Networks, IReadOnlyList<InventoryVolumeRequest>? Volumes,
    IReadOnlyList<InventoryDatabaseRequest>? Databases, IReadOnlyList<InventoryDependencyRequest>? Dependencies,
    IReadOnlyList<InventoryHealthRequest>? HealthObservations, IReadOnlyList<InventoryDeploymentRequest>? Deployments,
    IReadOnlyList<InventoryBackupRequest>? Backups);

public sealed record SynchronizeInventoryRequest(
    string SourceKey, string SourceHash, DateTimeOffset CapturedAt,
    IReadOnlyList<InventoryHostRequest>? Hosts, IReadOnlyList<InventoryServiceRequest>? Services);

public sealed record InventorySyncResponse(
    Guid SnapshotId, bool AlreadyImported, int AddedServices, int UpdatedServices, int MissingServices,
    int PreservedEditorialProfiles, int PreservedOverrides);

public sealed record CuratedServiceProfileRequest(
    string SourceKey, string? DisplayName, string? Summary, string? Category, string? Purpose,
    string? RepositoryUrl, string? LiveUrl, IReadOnlyList<string>? Tags, bool Reviewed, bool Archived);

public sealed record ImportCuratedInventoryRequest(
    SynchronizeInventoryRequest Inventory, IReadOnlyList<CuratedServiceProfileRequest>? Services);

public sealed record ImportCuratedInventoryResponse(
    InventorySyncResponse Inventory, int CreatedEditorialProfiles, int ConfirmedServices, int ArchivedServices);

using ItWorx.KnowledgeHub.Domain.Infrastructure;

namespace ItWorx.KnowledgeHub.Application.Infrastructure;

public sealed record InfrastructureServiceGraph(
    InfrastructureService Service,
    EditorialProfile? EditorialProfile,
    string EditorialETag,
    IReadOnlyList<ManualOverride> Overrides,
    IReadOnlyList<ServiceComponent> Components,
    IReadOnlyList<InfrastructureEndpoint> Endpoints,
    IReadOnlyList<InfrastructureNetwork> Networks,
    IReadOnlyList<InfrastructureVolume> Volumes,
    IReadOnlyList<InfrastructureDatabase> Databases,
    IReadOnlyList<ServiceDependency> Dependencies,
    IReadOnlyList<HealthObservation> HealthObservations,
    IReadOnlyList<DeploymentReference> Deployments,
    IReadOnlyList<BackupCoverage> Backups);

/// <summary>A catalog-list row with only what a summary view actually renders —
/// counts, not the full related-fact rows <see cref="InfrastructureServiceGraph"/>
/// carries for a single service's detail page
/// (docs/adr/ADR-026-v2-r2-infrastructure-scale-and-sync-durability.md, V2-R2).
/// </summary>
public sealed record InfrastructureServiceSummaryRow(
    InfrastructureService Service,
    EditorialProfile? EditorialProfile,
    string? ProjectName,
    string? PrimaryEndpointUrl,
    int ComponentCount,
    int EndpointCount,
    int VolumeCount,
    int DatabaseCount);

/// <summary>One cursor page of the service catalog, plus how many services the
/// current filters match in total. <paramref name="TotalCount"/> is deliberately the
/// count of the *filtered* catalog rather than of the returned page: an operator
/// filtering 80 services down to 6 needs to see "6", and needs to see it before
/// paging to the end.</summary>
public sealed record InfrastructureServiceSummaryPage(
    IReadOnlyList<InfrastructureServiceSummaryRow> Items, string? NextCursor, int TotalCount);

public enum ServiceCatalogStatus { Attention, Healthy, Missing }

/// <summary>A single volume plus just enough about its owning service to render a
/// storage row — not the service's other eight fact types
/// (V2-R2, same over-fetch class of finding as
/// <see cref="InfrastructureServiceSummaryRow"/>). <paramref name="ServiceDisplayName"/>
/// already applies the same editorial-display-name-over-detected-name preference
/// <c>InfrastructureEndpoints.ToSummary</c> uses elsewhere, so the storage view's
/// service names never silently regress to the raw detected name.</summary>
public sealed record InfrastructureVolumeRow(
    InfrastructureService Service, InfrastructureVolume Volume, string ServiceDisplayName);

/// <summary>Cursor-paginated storage listing (V2-R5,
/// docs/adr/ADR-029-v2-r5-final-hardening.md) — the same `{ items, nextCursor }` shape
/// already established for services (V2-R2). Previously an unbounded, unpaginated
/// full-table listing.</summary>
public sealed record InfrastructureVolumePage(IReadOnlyList<InfrastructureVolumeRow> Items, string? NextCursor);

public sealed record InfrastructureOverviewData(
    InventorySnapshot? LatestSnapshot,
    IReadOnlyList<InfrastructureHost> Hosts,
    int ServiceCount,
    int ProposedServiceCount,
    int MissingServiceCount,
    int UnhealthyServiceCount,
    int UnprotectedServiceCount);

public sealed record InventoryHostInput(
    string SourceKey,
    string Hostname,
    string? OperatingSystem,
    string? KernelVersion,
    string? Architecture,
    int LogicalCpuCount,
    long TotalMemoryBytes);

public sealed record InventoryComponentInput(
    string SourceKey, string Name, string? Kind, string? RuntimeId, string? Status, string? ImageReference, FactConfidence Confidence);

public sealed record InventoryEndpointInput(
    string SourceKey, string? Scheme, string? Host, int? PublishedPort, int? TargetPort, string? Url, bool IsPublic, FactConfidence Confidence);

public sealed record InventoryNetworkInput(
    string SourceKey, string Name, string? Driver, string? Scope, bool Internal, FactConfidence Confidence);

public sealed record InventoryVolumeInput(
    string SourceKey, string Name, string? MountPath, string? StorageClass, bool ReadOnly, long? SizeBytes, FactConfidence Confidence);

public sealed record InventoryDatabaseInput(
    string SourceKey, string Name, string? Engine, string? Version, string? Host, int? Port, bool HostPortPublished, FactConfidence Confidence);

public sealed record InventoryDependencyInput(
    string SourceKey, string DependsOnSourceKey, string? Kind, FactConfidence Confidence);

public sealed record InventoryHealthInput(
    string SourceKey, HealthState State, string? CheckKind, int? ResponseTimeMilliseconds, FactConfidence Confidence);

public sealed record InventoryDeploymentInput(
    string SourceKey, string? RepositoryUrl, string? Commit, string? ImageReference, string? ImageDigest,
    DateTimeOffset? DeployedAt, FactConfidence Confidence);

public sealed record InventoryBackupInput(
    string SourceKey, string? Method, string? Schedule, DateTimeOffset? LastSuccessfulAt, bool RestoreTested, FactConfidence Confidence);

public sealed record InventoryServiceInput(
    string SourceKey,
    string? HostSourceKey,
    string DetectedName,
    string? RuntimeKind,
    string? RuntimeStatus,
    HealthState Health,
    string? ImageReference,
    string? ImageDigest,
    string? RuntimeUser,
    bool ReadOnlyRootFilesystem,
    bool NoNewPrivileges,
    bool Privileged,
    FactConfidence Confidence,
    IReadOnlyList<InventoryComponentInput> Components,
    IReadOnlyList<InventoryEndpointInput> Endpoints,
    IReadOnlyList<InventoryNetworkInput> Networks,
    IReadOnlyList<InventoryVolumeInput> Volumes,
    IReadOnlyList<InventoryDatabaseInput> Databases,
    IReadOnlyList<InventoryDependencyInput> Dependencies,
    IReadOnlyList<InventoryHealthInput> HealthObservations,
    IReadOnlyList<InventoryDeploymentInput> Deployments,
    IReadOnlyList<InventoryBackupInput> Backups);

public sealed record InventorySnapshotInput(
    string SourceKey,
    string SourceHash,
    DateTimeOffset CapturedAt,
    IReadOnlyList<InventoryHostInput> Hosts,
    IReadOnlyList<InventoryServiceInput> Services);

public sealed record InventorySyncResult(
    Guid SnapshotId,
    bool AlreadyImported,
    int AddedServices,
    int UpdatedServices,
    int MissingServices,
    int PreservedEditorialProfiles,
    int PreservedOverrides);

public interface IInfrastructureRepository
{
    Task<InfrastructureOverviewData> GetOverviewAsync(Guid workspaceId, CancellationToken cancellationToken);

    /// <summary>Every service's full related-fact graph, unpaginated — kept only for
    /// the curated-import package matcher (<c>ImportCuratedInventoryPackageUseCase</c>),
    /// an infrequent, admin-triggered, already inventory-size-bounded batch operation
    /// that genuinely needs the whole set. Never call this from an HTTP list endpoint —
    /// use <see cref="ListServiceSummariesAsync"/> instead (V2-R2, docs/adr/ADR-026-
    /// v2-r2-infrastructure-scale-and-sync-durability.md).</summary>
    Task<IReadOnlyList<InfrastructureServiceGraph>> ListServicesAsync(
        Guid workspaceId, bool includeHidden, CancellationToken cancellationToken);

    /// <summary>Cursor-paginated, summary-only catalog listing (V2-R2): pages the
    /// service rows first, then fetches only editorial profiles and fact *counts* for
    /// the services on that one page — never every related fact row for every service
    /// in the workspace, regardless of workspace size. <paramref name="projectId"/>
    /// (V2-R5) is applied server-side on the same paginated query — the fix for the
    /// Project workspace previously fetching up to 200 services and filtering by
    /// project client-side (docs/adr/ADR-029-v2-r5-final-hardening.md).</summary>
    Task<InfrastructureServiceSummaryPage> ListServiceSummariesAsync(
        Guid workspaceId, bool includeHidden, bool favoritesOnly, Guid? projectId, string? search, ServiceCatalogStatus? status, string? cursor, int limit,
        CancellationToken cancellationToken);

    /// <summary>Cursor-paginated storage listing (V2-R5) — every volume across the
    /// workspace's services, only volumes and each owning service's display fields, not
    /// the other eight fact types a full <see cref="InfrastructureServiceGraph"/>
    /// carries (V2-R2). <paramref name="search"/> matches case-insensitively against
    /// the owning service's detected name and the volume's own name/mount path,
    /// server-side — never only within an already-loaded page.</summary>
    Task<InfrastructureVolumePage> ListVolumesAsync(
        Guid workspaceId, string? search, string? cursor, int limit, CancellationToken cancellationToken);

    Task<InfrastructureServiceGraph?> GetServiceAsync(Guid workspaceId, Guid serviceId, CancellationToken cancellationToken);

    Task<InfrastructureService?> FindServiceForReviewAsync(
        Guid workspaceId, Guid serviceId, CancellationToken cancellationToken);

    Task<IReadOnlyList<InventoryChange>> ListChangesAsync(
        Guid workspaceId, int limit, CancellationToken cancellationToken);

    Task<InventorySyncResult> ApplySnapshotAsync(
        Guid workspaceId, InventorySnapshotInput input, DateTimeOffset importedAt, CancellationToken cancellationToken);

    Task<EditorialProfile?> FindEditorialProfileForUpdateAsync(
        Guid workspaceId, InfrastructureObjectKind targetKind, Guid targetId, string expectedETag, CancellationToken cancellationToken);

    Task<bool> TargetExistsAsync(
        Guid workspaceId, InfrastructureObjectKind targetKind, Guid targetId, CancellationToken cancellationToken);

    void AddEditorialProfile(EditorialProfile profile);

    Task<ManualOverride?> FindOverrideAsync(
        Guid workspaceId, InfrastructureObjectKind targetKind, Guid targetId, string fieldName, CancellationToken cancellationToken);

    void AddOverride(ManualOverride manualOverride);

    Task RemoveOverrideAsync(Guid workspaceId, Guid overrideId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    Task<string?> GetEditorialETagAsync(Guid profileId, CancellationToken cancellationToken);
}

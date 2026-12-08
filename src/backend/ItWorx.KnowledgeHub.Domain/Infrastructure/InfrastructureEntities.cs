namespace ItWorx.KnowledgeHub.Domain.Infrastructure;

public sealed class InfrastructureHost
{
    private InfrastructureHost()
    {
    }

    public Guid Id { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public string SourceKey { get; private set; } = string.Empty;
    public string Hostname { get; private set; } = string.Empty;
    public string OperatingSystem { get; private set; } = string.Empty;
    public string KernelVersion { get; private set; } = string.Empty;
    public string Architecture { get; private set; } = string.Empty;
    public int LogicalCpuCount { get; private set; }
    public long TotalMemoryBytes { get; private set; }
    public InventoryPresence Presence { get; private set; }
    public Guid LastSnapshotId { get; private set; }
    public DateTimeOffset FirstSeenAt { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }

    public static InfrastructureHost Create(
        Guid workspaceId, string sourceKey, string hostname, DateTimeOffset now, Guid snapshotId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(hostname);
        return new InfrastructureHost
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            SourceKey = sourceKey.Trim(),
            Hostname = hostname.Trim(),
            Presence = InventoryPresence.Present,
            LastSnapshotId = snapshotId,
            FirstSeenAt = now,
            LastSeenAt = now
        };
    }

    public void Refresh(
        string hostname, string? operatingSystem, string? kernelVersion, string? architecture,
        int logicalCpuCount, long totalMemoryBytes, Guid snapshotId, DateTimeOffset observedAt)
    {
        Hostname = Required(hostname, nameof(hostname));
        OperatingSystem = Optional(operatingSystem);
        KernelVersion = Optional(kernelVersion);
        Architecture = Optional(architecture);
        LogicalCpuCount = Math.Max(0, logicalCpuCount);
        TotalMemoryBytes = Math.Max(0, totalMemoryBytes);
        Presence = InventoryPresence.Present;
        LastSnapshotId = snapshotId;
        LastSeenAt = observedAt;
    }

    public void MarkMissing(DateTimeOffset observedAt)
    {
        Presence = InventoryPresence.Missing;
        LastSeenAt = observedAt;
    }

    private static string Required(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        return value.Trim();
    }

    private static string Optional(string? value) => value?.Trim() ?? string.Empty;
}

public sealed class InfrastructureService
{
    private InfrastructureService()
    {
    }

    public Guid Id { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid? HostId { get; private set; }
    public string SourceKey { get; private set; } = string.Empty;
    public string DetectedName { get; private set; } = string.Empty;
    public string RuntimeKind { get; private set; } = string.Empty;
    public string RuntimeStatus { get; private set; } = string.Empty;
    public HealthState Health { get; private set; }
    public string ImageReference { get; private set; } = string.Empty;
    public string ImageDigest { get; private set; } = string.Empty;
    public string RuntimeUser { get; private set; } = string.Empty;
    public bool ReadOnlyRootFilesystem { get; private set; }
    public bool NoNewPrivileges { get; private set; }
    public bool Privileged { get; private set; }
    public InventoryPresence Presence { get; private set; }
    public FactConfidence Confidence { get; private set; }
    public Guid LastSnapshotId { get; private set; }
    public DateTimeOffset FirstSeenAt { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }

    public static InfrastructureService Create(
        Guid workspaceId, string sourceKey, string detectedName, DateTimeOffset now, Guid snapshotId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(detectedName);
        return new InfrastructureService
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            SourceKey = sourceKey.Trim(),
            DetectedName = detectedName.Trim(),
            Presence = InventoryPresence.Proposed,
            Confidence = FactConfidence.Medium,
            LastSnapshotId = snapshotId,
            FirstSeenAt = now,
            LastSeenAt = now
        };
    }

    public void Refresh(
        Guid? hostId, string detectedName, string? runtimeKind, string? runtimeStatus, HealthState health,
        string? imageReference, string? imageDigest, string? runtimeUser, bool readOnlyRootFilesystem,
        bool noNewPrivileges, bool privileged, FactConfidence confidence, Guid snapshotId, DateTimeOffset observedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(detectedName);
        HostId = hostId;
        DetectedName = detectedName.Trim();
        RuntimeKind = runtimeKind?.Trim() ?? string.Empty;
        RuntimeStatus = runtimeStatus?.Trim() ?? string.Empty;
        Health = health;
        ImageReference = imageReference?.Trim() ?? string.Empty;
        ImageDigest = imageDigest?.Trim() ?? string.Empty;
        RuntimeUser = runtimeUser?.Trim() ?? string.Empty;
        ReadOnlyRootFilesystem = readOnlyRootFilesystem;
        NoNewPrivileges = noNewPrivileges;
        Privileged = privileged;
        Confidence = confidence;
        Presence = Presence switch
        {
            InventoryPresence.Proposed => InventoryPresence.Proposed,
            InventoryPresence.Archived => InventoryPresence.Archived,
            _ => InventoryPresence.Present
        };
        LastSnapshotId = snapshotId;
        LastSeenAt = observedAt;
    }

    public void Confirm() => Presence = InventoryPresence.Present;

    public void Reject() => Presence = InventoryPresence.Archived;

    public void MarkMissing(DateTimeOffset observedAt)
    {
        if (Presence != InventoryPresence.Archived)
        {
            Presence = InventoryPresence.Missing;
            Health = HealthState.Unknown;
            RuntimeStatus = "unknown";
        }
        // Keep the time it was last actually present; absence is captured by the snapshot.
    }

    public void Archive() => Presence = InventoryPresence.Archived;
}

public abstract class ServiceFactEntity
{
    public Guid Id { get; protected set; }
    public Guid WorkspaceId { get; protected set; }
    public Guid ServiceId { get; protected set; }
    public string SourceKey { get; protected set; } = string.Empty;
    public FactConfidence Confidence { get; protected set; }
    public Guid LastSnapshotId { get; protected set; }
    public DateTimeOffset ObservedAt { get; protected set; }
}

public sealed class ServiceComponent : ServiceFactEntity
{
    private ServiceComponent()
    {
    }

    public string Name { get; private set; } = string.Empty;
    public string Kind { get; private set; } = string.Empty;
    public string RuntimeId { get; private set; } = string.Empty;
    public string Status { get; private set; } = string.Empty;
    public string ImageReference { get; private set; } = string.Empty;

    public static ServiceComponent Create(Guid workspaceId, Guid serviceId, string sourceKey) =>
        new() { Id = Guid.NewGuid(), WorkspaceId = workspaceId, ServiceId = serviceId, SourceKey = sourceKey.Trim() };

    public void Refresh(string name, string? kind, string? runtimeId, string? status, string? imageReference, FactConfidence confidence, Guid snapshotId, DateTimeOffset observedAt)
    {
        Name = name.Trim(); Kind = kind?.Trim() ?? string.Empty; RuntimeId = runtimeId?.Trim() ?? string.Empty;
        Status = status?.Trim() ?? string.Empty; ImageReference = imageReference?.Trim() ?? string.Empty;
        Confidence = confidence; LastSnapshotId = snapshotId; ObservedAt = observedAt;
    }
}

public sealed class InfrastructureEndpoint : ServiceFactEntity
{
    private InfrastructureEndpoint()
    {
    }

    public string Scheme { get; private set; } = string.Empty;
    public string Host { get; private set; } = string.Empty;
    public int? PublishedPort { get; private set; }
    public int? TargetPort { get; private set; }
    public string Url { get; private set; } = string.Empty;
    public bool IsPublic { get; private set; }

    public static InfrastructureEndpoint Create(Guid workspaceId, Guid serviceId, string sourceKey) =>
        new() { Id = Guid.NewGuid(), WorkspaceId = workspaceId, ServiceId = serviceId, SourceKey = sourceKey.Trim() };

    public void Refresh(string? scheme, string? host, int? publishedPort, int? targetPort, string? url, bool isPublic, FactConfidence confidence, Guid snapshotId, DateTimeOffset observedAt)
    {
        Scheme = scheme?.Trim() ?? string.Empty; Host = host?.Trim() ?? string.Empty;
        PublishedPort = NormalizePort(publishedPort); TargetPort = NormalizePort(targetPort);
        Url = url?.Trim() ?? string.Empty; IsPublic = isPublic; Confidence = confidence;
        LastSnapshotId = snapshotId; ObservedAt = observedAt;
    }

    private static int? NormalizePort(int? port) => port is >= 1 and <= 65535 ? port : null;
}

public sealed class InfrastructureNetwork : ServiceFactEntity
{
    private InfrastructureNetwork()
    {
    }

    public string Name { get; private set; } = string.Empty;
    public string Driver { get; private set; } = string.Empty;
    public string Scope { get; private set; } = string.Empty;
    public bool Internal { get; private set; }

    public static InfrastructureNetwork Create(Guid workspaceId, Guid serviceId, string sourceKey) =>
        new() { Id = Guid.NewGuid(), WorkspaceId = workspaceId, ServiceId = serviceId, SourceKey = sourceKey.Trim() };

    public void Refresh(string name, string? driver, string? scope, bool internalNetwork, FactConfidence confidence, Guid snapshotId, DateTimeOffset observedAt)
    {
        Name = name.Trim(); Driver = driver?.Trim() ?? string.Empty; Scope = scope?.Trim() ?? string.Empty;
        Internal = internalNetwork; Confidence = confidence; LastSnapshotId = snapshotId; ObservedAt = observedAt;
    }
}

public sealed class InfrastructureVolume : ServiceFactEntity
{
    private InfrastructureVolume()
    {
    }

    public string Name { get; private set; } = string.Empty;
    public string MountPath { get; private set; } = string.Empty;
    public string StorageClass { get; private set; } = string.Empty;
    public bool ReadOnly { get; private set; }
    public long? SizeBytes { get; private set; }

    public static InfrastructureVolume Create(Guid workspaceId, Guid serviceId, string sourceKey) =>
        new() { Id = Guid.NewGuid(), WorkspaceId = workspaceId, ServiceId = serviceId, SourceKey = sourceKey.Trim() };

    public void Refresh(string name, string? mountPath, string? storageClass, bool readOnly, long? sizeBytes, FactConfidence confidence, Guid snapshotId, DateTimeOffset observedAt)
    {
        Name = name.Trim(); MountPath = mountPath?.Trim() ?? string.Empty; StorageClass = storageClass?.Trim() ?? string.Empty;
        ReadOnly = readOnly; SizeBytes = sizeBytes is >= 0 ? sizeBytes : null; Confidence = confidence;
        LastSnapshotId = snapshotId; ObservedAt = observedAt;
    }
}

public sealed class InfrastructureDatabase : ServiceFactEntity
{
    private InfrastructureDatabase()
    {
    }

    public string Name { get; private set; } = string.Empty;
    public string Engine { get; private set; } = string.Empty;
    public string Version { get; private set; } = string.Empty;
    public string Host { get; private set; } = string.Empty;
    public int? Port { get; private set; }
    public bool HostPortPublished { get; private set; }

    public static InfrastructureDatabase Create(Guid workspaceId, Guid serviceId, string sourceKey) =>
        new() { Id = Guid.NewGuid(), WorkspaceId = workspaceId, ServiceId = serviceId, SourceKey = sourceKey.Trim() };

    public void Refresh(string name, string? engine, string? version, string? host, int? port, bool hostPortPublished, FactConfidence confidence, Guid snapshotId, DateTimeOffset observedAt)
    {
        Name = name.Trim(); Engine = engine?.Trim() ?? string.Empty; Version = version?.Trim() ?? string.Empty;
        Host = host?.Trim() ?? string.Empty; Port = port is >= 1 and <= 65535 ? port : null;
        HostPortPublished = hostPortPublished; Confidence = confidence; LastSnapshotId = snapshotId; ObservedAt = observedAt;
    }
}

public sealed class ServiceDependency : ServiceFactEntity
{
    private ServiceDependency()
    {
    }

    public Guid? DependsOnServiceId { get; private set; }
    public string DependsOnSourceKey { get; private set; } = string.Empty;
    public string Kind { get; private set; } = string.Empty;

    public static ServiceDependency Create(Guid workspaceId, Guid serviceId, string sourceKey) =>
        new() { Id = Guid.NewGuid(), WorkspaceId = workspaceId, ServiceId = serviceId, SourceKey = sourceKey.Trim() };

    public void Refresh(Guid? dependsOnServiceId, string dependsOnSourceKey, string? kind, FactConfidence confidence, Guid snapshotId, DateTimeOffset observedAt)
    {
        DependsOnServiceId = dependsOnServiceId; DependsOnSourceKey = dependsOnSourceKey.Trim(); Kind = kind?.Trim() ?? string.Empty;
        Confidence = confidence; LastSnapshotId = snapshotId; ObservedAt = observedAt;
    }
}

public sealed class HealthObservation : ServiceFactEntity
{
    private HealthObservation()
    {
    }

    public HealthState State { get; private set; }
    public string CheckKind { get; private set; } = string.Empty;
    public int? ResponseTimeMilliseconds { get; private set; }

    public static HealthObservation Create(Guid workspaceId, Guid serviceId, string sourceKey, HealthState state, string? checkKind, int? responseTimeMilliseconds, FactConfidence confidence, Guid snapshotId, DateTimeOffset observedAt) =>
        new()
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ServiceId = serviceId,
            SourceKey = sourceKey.Trim(),
            State = state,
            CheckKind = checkKind?.Trim() ?? string.Empty,
            ResponseTimeMilliseconds = responseTimeMilliseconds is >= 0 ? responseTimeMilliseconds : null,
            Confidence = confidence,
            LastSnapshotId = snapshotId,
            ObservedAt = observedAt
        };

    public void Refresh(
        HealthState state, string? checkKind, int? responseTimeMilliseconds, FactConfidence confidence,
        Guid snapshotId, DateTimeOffset observedAt)
    {
        State = state;
        CheckKind = checkKind?.Trim() ?? string.Empty;
        ResponseTimeMilliseconds = responseTimeMilliseconds is >= 0 ? responseTimeMilliseconds : null;
        Confidence = confidence;
        LastSnapshotId = snapshotId;
        ObservedAt = observedAt;
    }
}

public sealed class DeploymentReference : ServiceFactEntity
{
    private DeploymentReference()
    {
    }

    public string RepositoryUrl { get; private set; } = string.Empty;
    public string Commit { get; private set; } = string.Empty;
    public string ImageReference { get; private set; } = string.Empty;
    public string ImageDigest { get; private set; } = string.Empty;
    public DateTimeOffset? DeployedAt { get; private set; }

    public static DeploymentReference Create(Guid workspaceId, Guid serviceId, string sourceKey) =>
        new() { Id = Guid.NewGuid(), WorkspaceId = workspaceId, ServiceId = serviceId, SourceKey = sourceKey.Trim() };

    public void Refresh(string? repositoryUrl, string? commit, string? imageReference, string? imageDigest, DateTimeOffset? deployedAt, FactConfidence confidence, Guid snapshotId, DateTimeOffset observedAt)
    {
        RepositoryUrl = repositoryUrl?.Trim() ?? string.Empty; Commit = commit?.Trim() ?? string.Empty;
        ImageReference = imageReference?.Trim() ?? string.Empty; ImageDigest = imageDigest?.Trim() ?? string.Empty;
        DeployedAt = deployedAt; Confidence = confidence; LastSnapshotId = snapshotId; ObservedAt = observedAt;
    }
}

public sealed class BackupCoverage : ServiceFactEntity
{
    private BackupCoverage()
    {
    }

    public string Method { get; private set; } = string.Empty;
    public string Schedule { get; private set; } = string.Empty;
    public DateTimeOffset? LastSuccessfulAt { get; private set; }
    public bool RestoreTested { get; private set; }

    public static BackupCoverage Create(Guid workspaceId, Guid serviceId, string sourceKey) =>
        new() { Id = Guid.NewGuid(), WorkspaceId = workspaceId, ServiceId = serviceId, SourceKey = sourceKey.Trim() };

    public void Refresh(string? method, string? schedule, DateTimeOffset? lastSuccessfulAt, bool restoreTested, FactConfidence confidence, Guid snapshotId, DateTimeOffset observedAt)
    {
        Method = method?.Trim() ?? string.Empty; Schedule = schedule?.Trim() ?? string.Empty;
        LastSuccessfulAt = lastSuccessfulAt; RestoreTested = restoreTested; Confidence = confidence;
        LastSnapshotId = snapshotId; ObservedAt = observedAt;
    }
}

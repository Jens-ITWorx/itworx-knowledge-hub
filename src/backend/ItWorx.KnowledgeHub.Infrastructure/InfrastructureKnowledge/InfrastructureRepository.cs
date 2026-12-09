using System.Globalization;
using System.Text;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Infrastructure;
using ItWorx.KnowledgeHub.Domain.Infrastructure;
using ItWorx.KnowledgeHub.Domain.Sources;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ItWorx.KnowledgeHub.Infrastructure.InfrastructureKnowledge;

public sealed class InfrastructureRepository(KnowledgeHubDbContext db) : IInfrastructureRepository
{
    public Task<InfrastructureService?> FindServiceForReviewAsync(
        Guid workspaceId, Guid serviceId, CancellationToken cancellationToken) =>
        db.InfrastructureServices.SingleOrDefaultAsync(
            service => service.WorkspaceId == workspaceId && service.Id == serviceId,
            cancellationToken);

    public async Task<InfrastructureOverviewData> GetOverviewAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var latestSnapshot = await db.InventorySnapshots.AsNoTracking()
            .Where(snapshot => snapshot.WorkspaceId == workspaceId)
            .OrderByDescending(snapshot => snapshot.CapturedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var hosts = await db.InfrastructureHosts.AsNoTracking()
            .Where(host => host.WorkspaceId == workspaceId)
            .OrderBy(host => host.Hostname)
            .ToListAsync(cancellationToken);

        // An editorially archived service remains addressable with its facts and
        // history, but no longer belongs to the active operational totals. Inventory
        // archives (for rejected proposals) are likewise not active services.
        var services = db.InfrastructureServices.AsNoTracking()
            .Where(service => service.WorkspaceId == workspaceId
                && service.Presence != InventoryPresence.Archived
                && !db.EditorialProfiles.Any(profile =>
                    profile.WorkspaceId == workspaceId
                    && profile.TargetKind == InfrastructureObjectKind.Service
                    && profile.TargetId == service.Id
                    && profile.IsArchived));
        var serviceCount = await services.CountAsync(cancellationToken);
        var proposed = await services.CountAsync(service => service.Presence == InventoryPresence.Proposed, cancellationToken);
        var missing = await services.CountAsync(service => service.Presence == InventoryPresence.Missing, cancellationToken);
        var unhealthy = await services.CountAsync(
            service => service.Health == HealthState.Unhealthy || service.Health == HealthState.Degraded,
            cancellationToken);
        var protectedServiceIds = db.BackupCoverages.AsNoTracking()
            .Where(backup => backup.WorkspaceId == workspaceId)
            .Select(backup => backup.ServiceId);
        var unprotected = await services.CountAsync(
            service => service.Presence != InventoryPresence.Archived && !protectedServiceIds.Contains(service.Id),
            cancellationToken);

        return new InfrastructureOverviewData(latestSnapshot, hosts, serviceCount, proposed, missing, unhealthy, unprotected);
    }

    public async Task<IReadOnlyList<InfrastructureServiceGraph>> ListServicesAsync(
        Guid workspaceId, bool includeHidden, CancellationToken cancellationToken)
    {
        var services = await db.InfrastructureServices.AsNoTracking()
            .Where(service => service.WorkspaceId == workspaceId)
            .OrderBy(service => service.DetectedName)
            .ToListAsync(cancellationToken);

        var graphs = await BuildGraphsAsync(workspaceId, services, cancellationToken);
        // includeHidden=false is the ordinary reader-facing catalog (ServicesCatalogPage,
        // DashboardPage): it excludes unreviewed/rejected inventory facts and manually
        // archived profiles, while Missing stays visible so operators can notice a
        // service disappeared (ADR-023). Archived profiles retain their facts and can
        // still be reached with includeHidden=true for recovery or reference.
        return includeHidden
            ? graphs
            : graphs.Where(graph =>
                graph.EditorialProfile?.IsHidden != true
                && graph.EditorialProfile?.IsArchived != true
                && graph.Service.Presence is InventoryPresence.Present or InventoryPresence.Missing)
                .ToArray();
    }

    public async Task<InfrastructureServiceSummaryPage> ListServiceSummariesAsync(
        Guid workspaceId, bool includeHidden, bool favoritesOnly, Guid? projectId, string? search, ServiceCatalogStatus? status, string? cursor, int limit,
        CancellationToken cancellationToken)
    {
        var boundedLimit = Math.Clamp(limit, 1, 200);
        var query = db.InfrastructureServices.AsNoTracking().Where(service => service.WorkspaceId == workspaceId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            // Server-side across the whole catalog, not only an already-loaded page
            // (docs/adr/ADR-029-v2-r5-final-hardening.md) — matches detected name,
            // image reference, and the editorial display name/category if set.
            var pattern = $"%{search.Trim()}%";
            query = query.Where(service =>
                EF.Functions.ILike(service.DetectedName, pattern)
                || EF.Functions.ILike(service.ImageReference, pattern)
                || db.EditorialProfiles.Any(profile =>
                    profile.WorkspaceId == workspaceId
                    && profile.TargetKind == InfrastructureObjectKind.Service
                    && profile.TargetId == service.Id
                    && (EF.Functions.ILike(profile.DisplayName, pattern) || EF.Functions.ILike(profile.Category, pattern))));
        }

        if (favoritesOnly)
        {
            query = query.Where(service => db.EditorialProfiles.Any(profile =>
                profile.WorkspaceId == workspaceId && profile.TargetKind == InfrastructureObjectKind.Service
                && profile.TargetId == service.Id && profile.IsFavorite));
        }

        if (projectId is { } projectFilter)
        {
            // Server-side, on the same paginated/indexed query — the fix for the
            // Project workspace previously fetching up to 200 services and filtering
            // by project client-side (docs/adr/ADR-029-v2-r5-final-hardening.md).
            query = query.Where(service =>
                db.EditorialProfiles.Any(profile =>
                    profile.WorkspaceId == workspaceId
                    && profile.TargetKind == InfrastructureObjectKind.Service
                    && profile.TargetId == service.Id
                    && profile.ProjectId == projectFilter));
        }

        if (status is { } catalogStatus)
        {
            query = catalogStatus switch
            {
                ServiceCatalogStatus.Attention => query.Where(service =>
                    service.Presence == InventoryPresence.Missing
                    || service.Health == HealthState.Unhealthy
                    || service.Health == HealthState.Degraded),
                ServiceCatalogStatus.Healthy => query.Where(service =>
                    service.Presence != InventoryPresence.Missing && service.Health == HealthState.Healthy),
                ServiceCatalogStatus.Missing => query.Where(service => service.Presence == InventoryPresence.Missing),
                _ => query
            };
        }

        if (!includeHidden)
        {
            // Same visibility rule as the legacy ListServicesAsync path (a rejected or
            // still-unreviewed service must never look confirmed), applied server-side
            // so the LIMIT below actually bounds the query instead of an in-memory
            // filter silently shrinking an already-paginated page.
            query = query.Where(service =>
                (service.Presence == InventoryPresence.Present || service.Presence == InventoryPresence.Missing)
                && !db.EditorialProfiles.Any(profile =>
                    profile.WorkspaceId == workspaceId
                    && profile.TargetKind == InfrastructureObjectKind.Service
                    && profile.TargetId == service.Id
                    && (profile.IsHidden || profile.IsArchived)));
        }

        // Counted before the cursor predicate is applied, so it answers "how many
        // services match these filters" rather than "how many are left after the page
        // I already scrolled past". Uses the same WorkspaceId/DetectedName/Id index as
        // the page query itself.
        var totalCount = await query.CountAsync(cancellationToken);

        if (TryDecodeNameCursor(cursor, out var afterName, out var afterId))
        {
            query = query.Where(service =>
                service.DetectedName.CompareTo(afterName) > 0
                || (service.DetectedName == afterName && service.Id.CompareTo(afterId) > 0));
        }

        var rows = await query
            .OrderBy(service => service.DetectedName)
            .ThenBy(service => service.Id)
            .Take(boundedLimit + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > boundedLimit;
        var page = hasMore ? rows[..boundedLimit] : rows;
        var nextCursor = hasMore ? EncodeNameCursor(page[^1].DetectedName, page[^1].Id) : null;

        var ids = page.Select(service => service.Id).ToArray();
        var profiles = await db.EditorialProfiles.AsNoTracking()
            .Where(profile => profile.WorkspaceId == workspaceId
                && profile.TargetKind == InfrastructureObjectKind.Service && ids.Contains(profile.TargetId))
            .ToDictionaryAsync(profile => profile.TargetId, cancellationToken);

        // Counts only, scoped to this one page's service IDs — never every related row
        // for every service in the workspace (the over-fetch BuildGraphsAsync accepts
        // for a *single* service's own detail page, but not for a list of N of them).
        var componentCounts = await CountByServiceAsync(db.ServiceComponents, ids, cancellationToken);
        var endpointCounts = await CountByServiceAsync(db.InfrastructureEndpoints, ids, cancellationToken);
        var volumeCounts = await CountByServiceAsync(db.InfrastructureVolumes, ids, cancellationToken);
        var databaseCounts = await CountByServiceAsync(db.InfrastructureDatabases, ids, cancellationToken);
        var primaryEndpoints = await db.InfrastructureEndpoints.AsNoTracking()
            .Where(endpoint => ids.Contains(endpoint.ServiceId))
            .GroupBy(endpoint => endpoint.ServiceId)
            .Select(group => new { ServiceId = group.Key, Url = group.OrderByDescending(endpoint => endpoint.IsPublic).ThenBy(endpoint => endpoint.Url).Select(endpoint => endpoint.Url).First() })
            .ToDictionaryAsync(row => row.ServiceId, row => row.Url, cancellationToken);
        var projectIds = profiles.Values.Where(profile => profile.ProjectId.HasValue).Select(profile => profile.ProjectId!.Value).Distinct().ToArray();
        var projectNames = projectIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await db.Projects.AsNoTracking().Where(project => projectIds.Contains(project.Id))
                .ToDictionaryAsync(project => project.Id, project => project.Name, cancellationToken);

        var items = page.Select(service => new InfrastructureServiceSummaryRow(
            service,
            profiles.GetValueOrDefault(service.Id),
            profiles.TryGetValue(service.Id, out var profile) && profile.ProjectId is { } profileProjectId
                ? projectNames.GetValueOrDefault(profileProjectId)
                : null,
            primaryEndpoints.GetValueOrDefault(service.Id),
            componentCounts.GetValueOrDefault(service.Id),
            endpointCounts.GetValueOrDefault(service.Id),
            volumeCounts.GetValueOrDefault(service.Id),
            databaseCounts.GetValueOrDefault(service.Id))).ToArray();

        return new InfrastructureServiceSummaryPage(items, nextCursor, totalCount);
    }

    public async Task<InfrastructureVolumePage> ListVolumesAsync(
        Guid workspaceId, string? search, string? cursor, int limit, CancellationToken cancellationToken)
    {
        var boundedLimit = Math.Clamp(limit, 1, 200);
        var query =
            from volume in db.InfrastructureVolumes.AsNoTracking()
            join service in db.InfrastructureServices.AsNoTracking() on volume.ServiceId equals service.Id
            where service.WorkspaceId == workspaceId
            select new { Service = service, Volume = volume };

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(row =>
                EF.Functions.ILike(row.Service.DetectedName, pattern)
                || EF.Functions.ILike(row.Volume.Name, pattern)
                || (row.Volume.MountPath != null && EF.Functions.ILike(row.Volume.MountPath, pattern)));
        }

        if (TryDecodeVolumeCursor(cursor, out var afterServiceName, out var afterVolumeName, out var afterVolumeId))
        {
            query = query.Where(row =>
                row.Service.DetectedName.CompareTo(afterServiceName) > 0
                || (row.Service.DetectedName == afterServiceName && row.Volume.Name.CompareTo(afterVolumeName) > 0)
                || (row.Service.DetectedName == afterServiceName && row.Volume.Name == afterVolumeName
                    && row.Volume.Id.CompareTo(afterVolumeId) > 0));
        }

        var rows = await query
            .OrderBy(row => row.Service.DetectedName)
            .ThenBy(row => row.Volume.Name)
            .ThenBy(row => row.Volume.Id)
            .Take(boundedLimit + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > boundedLimit;
        var page = hasMore ? rows[..boundedLimit] : rows;
        var nextCursor = hasMore
            ? EncodeVolumeCursor(page[^1].Service.DetectedName, page[^1].Volume.Name, page[^1].Volume.Id)
            : null;

        var serviceIds = page.Select(row => row.Service.Id).Distinct().ToArray();
        var displayNames = await db.EditorialProfiles.AsNoTracking()
            .Where(profile => profile.WorkspaceId == workspaceId
                && profile.TargetKind == InfrastructureObjectKind.Service && serviceIds.Contains(profile.TargetId))
            .ToDictionaryAsync(profile => profile.TargetId, profile => profile.DisplayName, cancellationToken);

        var items = page.Select(row => new InfrastructureVolumeRow(
            row.Service,
            row.Volume,
            displayNames.TryGetValue(row.Service.Id, out var displayName) && !string.IsNullOrWhiteSpace(displayName)
                ? displayName
                : row.Service.DetectedName)).ToArray();

        return new InfrastructureVolumePage(items, nextCursor);
    }

    private static async Task<Dictionary<Guid, int>> CountByServiceAsync<TEntity>(
        DbSet<TEntity> set, Guid[] serviceIds, CancellationToken cancellationToken)
        where TEntity : ServiceFactEntity
    {
        if (serviceIds.Length == 0)
        {
            return [];
        }

        return await set.AsNoTracking()
            .Where(row => serviceIds.Contains(row.ServiceId))
            .GroupBy(row => row.ServiceId)
            .Select(group => new { ServiceId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.ServiceId, row => row.Count, cancellationToken);
    }

    private const int NameCursorGuidWidth = 32;

    private static string EncodeNameCursor(string name, Guid id) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(
            name.Length.ToString(CultureInfo.InvariantCulture) + ":" + name + id.ToString("N", CultureInfo.InvariantCulture)));

    private static bool TryDecodeNameCursor(string? cursor, out string name, out Guid id)
    {
        name = string.Empty;
        id = Guid.Empty;

        if (string.IsNullOrEmpty(cursor))
        {
            return false;
        }

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            var separatorIndex = decoded.IndexOf(':', StringComparison.Ordinal);
            if (separatorIndex < 0
                || !int.TryParse(decoded[..separatorIndex], NumberStyles.None, CultureInfo.InvariantCulture, out var nameLength))
            {
                return false;
            }

            var remainder = decoded[(separatorIndex + 1)..];
            if (remainder.Length != nameLength + NameCursorGuidWidth || !Guid.TryParse(remainder[nameLength..], out id))
            {
                id = Guid.Empty;
                return false;
            }

            name = remainder[..nameLength];
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Same length-prefixed opaque-cursor scheme as <see cref="EncodeNameCursor"/>,
    /// widened to the storage listing's compound sort key (service name, volume name,
    /// volume ID) — never a raw offset, so pagination stays stable under concurrent
    /// inventory-sync writes.</summary>
    private static string EncodeVolumeCursor(string serviceName, string volumeName, Guid volumeId) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(
            serviceName.Length.ToString(CultureInfo.InvariantCulture) + ":" +
            volumeName.Length.ToString(CultureInfo.InvariantCulture) + ":" +
            serviceName + volumeName + volumeId.ToString("N", CultureInfo.InvariantCulture)));

    private static bool TryDecodeVolumeCursor(string? cursor, out string serviceName, out string volumeName, out Guid volumeId)
    {
        serviceName = string.Empty;
        volumeName = string.Empty;
        volumeId = Guid.Empty;

        if (string.IsNullOrEmpty(cursor))
        {
            return false;
        }

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            var parts = decoded.Split(':', 3);
            if (parts.Length != 3
                || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var serviceNameLength)
                || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var volumeNameLength))
            {
                return false;
            }

            var remainder = parts[2];
            if (remainder.Length != serviceNameLength + volumeNameLength + NameCursorGuidWidth
                || !Guid.TryParse(remainder[(serviceNameLength + volumeNameLength)..], out volumeId))
            {
                volumeId = Guid.Empty;
                return false;
            }

            serviceName = remainder[..serviceNameLength];
            volumeName = remainder[serviceNameLength..(serviceNameLength + volumeNameLength)];
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public async Task<InfrastructureServiceGraph?> GetServiceAsync(
        Guid workspaceId, Guid serviceId, CancellationToken cancellationToken)
    {
        var service = await db.InfrastructureServices.AsNoTracking()
            .FirstOrDefaultAsync(row => row.WorkspaceId == workspaceId && row.Id == serviceId, cancellationToken);
        if (service is null)
        {
            return null;
        }

        var graphs = await BuildGraphsAsync(workspaceId, [service], cancellationToken);
        return graphs[0];
    }

    public async Task<IReadOnlyList<InventoryChange>> ListChangesAsync(
        Guid workspaceId, int limit, CancellationToken cancellationToken) =>
        await db.InventoryChanges.AsNoTracking()
            .Where(change => change.WorkspaceId == workspaceId)
            .OrderByDescending(change => change.RecordedAt)
            .ThenBy(change => change.SourceKey)
            .Take(Math.Clamp(limit, 1, 500))
            .ToListAsync(cancellationToken);

    public async Task<InventorySyncResult> ApplySnapshotAsync(
        Guid workspaceId, InventorySnapshotInput input, DateTimeOffset importedAt, CancellationToken cancellationToken)
    {
        var normalizedHash = input.SourceHash.Trim().ToLowerInvariant();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Serialize imports for one workspace before checking idempotency or age.
        // Concurrent snapshots must not resurrect older container facts.
        var lockKey = "knowledge-hub:inventory:" + workspaceId.ToString("N");
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({lockKey}))", cancellationToken);
        // Lock the current registry row in the same transaction as the inventory
        // mutation. An operator disable that commits first is observed here; one
        // arriving later waits until this snapshot commits.
        var sourceRows = await db.Set<DataSource>()
            .FromSqlInterpolated($"SELECT * FROM data_sources WHERE workspace_id = {workspaceId} AND source_key = 'inventory:default' FOR SHARE")
            .AsNoTracking().ToListAsync(cancellationToken);
        if (sourceRows.Any(source => !source.Enabled || source.Kind != DataSourceKind.Inventory))
            throw new InactiveInventorySourceException();
        var existingSnapshot = await db.InventorySnapshots.AsNoTracking()
            .FirstOrDefaultAsync(
                snapshot => snapshot.WorkspaceId == workspaceId && snapshot.SourceHash == normalizedHash,
                cancellationToken);

        if (existingSnapshot is not null)
        {
            return new InventorySyncResult(
                existingSnapshot.Id, true, 0, 0, 0,
                await db.EditorialProfiles.CountAsync(profile => profile.WorkspaceId == workspaceId, cancellationToken),
                await db.ManualOverrides.CountAsync(manualOverride => manualOverride.WorkspaceId == workspaceId, cancellationToken));
        }

        var latestCapture = await db.InventorySnapshots.AsNoTracking()
            .Where(item => item.WorkspaceId == workspaceId)
            .MaxAsync(item => (DateTimeOffset?)item.CapturedAt, cancellationToken);
        if (latestCapture > input.CapturedAt) throw new StaleInventorySnapshotException();
        var snapshot = InventorySnapshot.Create(
            workspaceId, input.SourceKey, normalizedHash, input.CapturedAt, importedAt, input.Hosts.Count, input.Services.Count);
        db.InventorySnapshots.Add(snapshot);

        var existingHosts = await db.InfrastructureHosts
            .Where(host => host.WorkspaceId == workspaceId)
            .ToDictionaryAsync(host => host.SourceKey, StringComparer.Ordinal, cancellationToken);
        var observedHostKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var hostInput in input.Hosts)
        {
            var sourceKey = hostInput.SourceKey.Trim();
            observedHostKeys.Add(sourceKey);
            if (!existingHosts.TryGetValue(sourceKey, out var host))
            {
                host = InfrastructureHost.Create(workspaceId, sourceKey, hostInput.Hostname, importedAt, snapshot.Id);
                db.InfrastructureHosts.Add(host);
                existingHosts.Add(sourceKey, host);
                db.InventoryChanges.Add(InventoryChange.Create(
                    workspaceId, snapshot.Id, InfrastructureObjectKind.Host, host.Id, sourceKey,
                    InventoryChangeKind.Added, ["object"], importedAt));
            }
            else
            {
                var changedFields = HostChangedFields(host, hostInput);
                if (changedFields.Count > 0)
                {
                    db.InventoryChanges.Add(InventoryChange.Create(
                        workspaceId, snapshot.Id, InfrastructureObjectKind.Host, host.Id, sourceKey,
                        InventoryChangeKind.Updated, changedFields, importedAt));
                }
            }

            host.Refresh(
                hostInput.Hostname, hostInput.OperatingSystem, hostInput.KernelVersion, hostInput.Architecture,
                hostInput.LogicalCpuCount, hostInput.TotalMemoryBytes, snapshot.Id, input.CapturedAt);
        }

        foreach (var host in existingHosts.Values.Where(host => !observedHostKeys.Contains(host.SourceKey)))
        {
            if (host.Presence != InventoryPresence.Missing)
            {
                host.MarkMissing(input.CapturedAt);
                db.InventoryChanges.Add(InventoryChange.Create(
                    workspaceId, snapshot.Id, InfrastructureObjectKind.Host, host.Id, host.SourceKey,
                    InventoryChangeKind.Missing, ["presence"], importedAt));
            }
        }

        var servicesBySource = await db.InfrastructureServices
            .Where(service => service.WorkspaceId == workspaceId)
            .ToDictionaryAsync(service => service.SourceKey, StringComparer.Ordinal, cancellationToken);
        var observedServiceKeys = new HashSet<string>(StringComparer.Ordinal);
        var addedServices = 0;
        var updatedServices = 0;

        foreach (var serviceInput in input.Services)
        {
            var sourceKey = serviceInput.SourceKey.Trim();
            observedServiceKeys.Add(sourceKey);
            var isNew = !servicesBySource.TryGetValue(sourceKey, out var service);
            if (isNew)
            {
                service = InfrastructureService.Create(workspaceId, sourceKey, serviceInput.DetectedName, importedAt, snapshot.Id);
                db.InfrastructureServices.Add(service);
                servicesBySource.Add(sourceKey, service);
                addedServices++;
                db.InventoryChanges.Add(InventoryChange.Create(
                    workspaceId, snapshot.Id, InfrastructureObjectKind.Service, service.Id, sourceKey,
                    InventoryChangeKind.Added, ["object"], importedAt));
            }
            else
            {
                var changedFields = ServiceChangedFields(service!, serviceInput);
                if (changedFields.Count > 0)
                {
                    updatedServices++;
                    db.InventoryChanges.Add(InventoryChange.Create(
                        workspaceId, snapshot.Id, InfrastructureObjectKind.Service, service!.Id, sourceKey,
                        service.Presence == InventoryPresence.Missing ? InventoryChangeKind.Restored : InventoryChangeKind.Updated,
                        changedFields, importedAt));
                }
            }

            var hostId = serviceInput.HostSourceKey is not null
                && existingHosts.TryGetValue(serviceInput.HostSourceKey.Trim(), out var linkedHost)
                    ? linkedHost.Id
                    : (Guid?)null;
            service!.Refresh(
                hostId, serviceInput.DetectedName, serviceInput.RuntimeKind, serviceInput.RuntimeStatus, serviceInput.Health,
                serviceInput.ImageReference, serviceInput.ImageDigest, serviceInput.RuntimeUser,
                serviceInput.ReadOnlyRootFilesystem, serviceInput.NoNewPrivileges, serviceInput.Privileged,
                serviceInput.Confidence, snapshot.Id, input.CapturedAt);
        }

        var missingServices = 0;
        foreach (var service in servicesBySource.Values.Where(service => !observedServiceKeys.Contains(service.SourceKey)))
        {
            if (service.Presence is not (InventoryPresence.Missing or InventoryPresence.Archived))
            {
                service.MarkMissing(input.CapturedAt);
                missingServices++;
                db.InventoryChanges.Add(InventoryChange.Create(
                    workspaceId, snapshot.Id, InfrastructureObjectKind.Service, service.Id, service.SourceKey,
                    InventoryChangeKind.Missing, ["presence"], importedAt));
            }
        }

        foreach (var serviceInput in input.Services)
        {
            var service = servicesBySource[serviceInput.SourceKey.Trim()];
            await SynchronizeFactsAsync(
                db.ServiceComponents, workspaceId, service.Id, snapshot.Id, input.CapturedAt,
                serviceInput.Components, item => item.SourceKey,
                item => ServiceComponent.Create(workspaceId, service.Id, item.SourceKey),
                (entity, item) => entity.Refresh(item.Name, item.Kind, item.RuntimeId, item.Status, item.ImageReference, item.Confidence, snapshot.Id, input.CapturedAt),
                cancellationToken);
            await SynchronizeFactsAsync(
                db.InfrastructureEndpoints, workspaceId, service.Id, snapshot.Id, input.CapturedAt,
                serviceInput.Endpoints, item => item.SourceKey,
                item => InfrastructureEndpoint.Create(workspaceId, service.Id, item.SourceKey),
                (entity, item) => entity.Refresh(item.Scheme, item.Host, item.PublishedPort, item.TargetPort, item.Url, item.IsPublic, item.Confidence, snapshot.Id, input.CapturedAt),
                cancellationToken);
            await SynchronizeFactsAsync(
                db.InfrastructureNetworks, workspaceId, service.Id, snapshot.Id, input.CapturedAt,
                serviceInput.Networks, item => item.SourceKey,
                item => InfrastructureNetwork.Create(workspaceId, service.Id, item.SourceKey),
                (entity, item) => entity.Refresh(item.Name, item.Driver, item.Scope, item.Internal, item.Confidence, snapshot.Id, input.CapturedAt),
                cancellationToken);
            await SynchronizeFactsAsync(
                db.InfrastructureVolumes, workspaceId, service.Id, snapshot.Id, input.CapturedAt,
                serviceInput.Volumes, item => item.SourceKey,
                item => InfrastructureVolume.Create(workspaceId, service.Id, item.SourceKey),
                (entity, item) => entity.Refresh(item.Name, item.MountPath, item.StorageClass, item.ReadOnly, item.SizeBytes, item.Confidence, snapshot.Id, input.CapturedAt),
                cancellationToken);
            await SynchronizeFactsAsync(
                db.InfrastructureDatabases, workspaceId, service.Id, snapshot.Id, input.CapturedAt,
                serviceInput.Databases, item => item.SourceKey,
                item => InfrastructureDatabase.Create(workspaceId, service.Id, item.SourceKey),
                (entity, item) => entity.Refresh(item.Name, item.Engine, item.Version, item.Host, item.Port, item.HostPortPublished, item.Confidence, snapshot.Id, input.CapturedAt),
                cancellationToken);
            await SynchronizeFactsAsync(
                db.ServiceDependencies, workspaceId, service.Id, snapshot.Id, input.CapturedAt,
                serviceInput.Dependencies, item => item.SourceKey,
                item => ServiceDependency.Create(workspaceId, service.Id, item.SourceKey),
                (entity, item) => entity.Refresh(
                    servicesBySource.TryGetValue(item.DependsOnSourceKey.Trim(), out var dependency) ? dependency.Id : null,
                    item.DependsOnSourceKey, item.Kind, item.Confidence, snapshot.Id, input.CapturedAt),
                cancellationToken);
            await SynchronizeFactsAsync(
                db.HealthObservations, workspaceId, service.Id, snapshot.Id, input.CapturedAt,
                serviceInput.HealthObservations, item => item.SourceKey,
                item => HealthObservation.Create(
                    workspaceId, service.Id, item.SourceKey, item.State, item.CheckKind,
                    item.ResponseTimeMilliseconds, item.Confidence, snapshot.Id, input.CapturedAt),
                (entity, item) => entity.Refresh(
                    item.State, item.CheckKind, item.ResponseTimeMilliseconds, item.Confidence, snapshot.Id, input.CapturedAt),
                cancellationToken);
            await SynchronizeFactsAsync(
                db.DeploymentReferences, workspaceId, service.Id, snapshot.Id, input.CapturedAt,
                serviceInput.Deployments, item => item.SourceKey,
                item => DeploymentReference.Create(workspaceId, service.Id, item.SourceKey),
                (entity, item) => entity.Refresh(item.RepositoryUrl, item.Commit, item.ImageReference, item.ImageDigest, item.DeployedAt, item.Confidence, snapshot.Id, input.CapturedAt),
                cancellationToken);
            await SynchronizeFactsAsync(
                db.BackupCoverages, workspaceId, service.Id, snapshot.Id, input.CapturedAt,
                serviceInput.Backups, item => item.SourceKey,
                item => BackupCoverage.Create(workspaceId, service.Id, item.SourceKey),
                (entity, item) => entity.Refresh(item.Method, item.Schedule, item.LastSuccessfulAt, item.RestoreTested, item.Confidence, snapshot.Id, input.CapturedAt),
                cancellationToken);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // V2-R2 (docs/adr/ADR-026-v2-r2-infrastructure-scale-and-sync-durability.md):
            // the check-then-act read at the top of this method has a genuine race —
            // two concurrent syncs of the exact same content (same normalized hash) can
            // both observe "no existing snapshot" and both reach these inserts. Which
            // specific unique index fires first is not deterministic: besides
            // ix_inventory_snapshots_workspace_id_source_hash itself, an identical
            // payload also re-inserts the same host and service source keys
            // (ix_infrastructure_hosts_workspace_id_source_key,
            // ix_infrastructure_services_workspace_id_source_key), so this deliberately
            // does not filter on one constraint name. The implicit rollback below
            // guarantees nothing from the losing attempt persists.
            db.ChangeTracker.Clear();
            await transaction.RollbackAsync(CancellationToken.None);

            var winningSnapshot = await db.InventorySnapshots.AsNoTracking()
                .FirstOrDefaultAsync(row => row.WorkspaceId == workspaceId && row.SourceHash == normalizedHash, cancellationToken);
            if (winningSnapshot is null)
            {
                // The unique-violation race was not actually about *this* identical
                // snapshot content — e.g. two genuinely different snapshots racing over
                // an overlapping host/service source key. That is a real conflict, not a
                // safe duplicate to swallow, so it must surface rather than being
                // reported as a false "already imported".
                throw;
            }

            // Re-querying for the snapshot the winning concurrent request just committed
            // and returning the same AlreadyImported shape the sequential-retry path
            // already returns makes this genuinely idempotent under real concurrency,
            // not only sequentially — never an unhandled 500 leaking a database
            // exception to the caller.
            return new InventorySyncResult(
                winningSnapshot.Id, true, 0, 0, 0,
                await db.EditorialProfiles.CountAsync(profile => profile.WorkspaceId == workspaceId, cancellationToken),
                await db.ManualOverrides.CountAsync(manualOverride => manualOverride.WorkspaceId == workspaceId, cancellationToken));
        }

        return new InventorySyncResult(
            snapshot.Id, false, addedServices, updatedServices, missingServices,
            await db.EditorialProfiles.CountAsync(profile => profile.WorkspaceId == workspaceId, cancellationToken),
            await db.ManualOverrides.CountAsync(manualOverride => manualOverride.WorkspaceId == workspaceId, cancellationToken));
    }

    public async Task<EditorialProfile?> FindEditorialProfileForUpdateAsync(
        Guid workspaceId, InfrastructureObjectKind targetKind, Guid targetId, string expectedETag, CancellationToken cancellationToken)
    {
        var profile = await db.EditorialProfiles.FirstOrDefaultAsync(
            row => row.WorkspaceId == workspaceId && row.TargetKind == targetKind && row.TargetId == targetId,
            cancellationToken);
        if (profile is null || !uint.TryParse(expectedETag, NumberStyles.None, CultureInfo.InvariantCulture, out var expectedXmin))
        {
            return null;
        }

        db.Entry(profile).Property("xmin").OriginalValue = expectedXmin;
        return profile;
    }

    public Task<bool> TargetExistsAsync(
        Guid workspaceId, InfrastructureObjectKind targetKind, Guid targetId, CancellationToken cancellationToken) =>
        targetKind switch
        {
            InfrastructureObjectKind.Host => db.InfrastructureHosts.AsNoTracking().AnyAsync(row => row.WorkspaceId == workspaceId && row.Id == targetId, cancellationToken),
            InfrastructureObjectKind.Service => db.InfrastructureServices.AsNoTracking().AnyAsync(row => row.WorkspaceId == workspaceId && row.Id == targetId, cancellationToken),
            InfrastructureObjectKind.Component => db.ServiceComponents.AsNoTracking().AnyAsync(row => row.WorkspaceId == workspaceId && row.Id == targetId, cancellationToken),
            InfrastructureObjectKind.Endpoint => db.InfrastructureEndpoints.AsNoTracking().AnyAsync(row => row.WorkspaceId == workspaceId && row.Id == targetId, cancellationToken),
            InfrastructureObjectKind.Network => db.InfrastructureNetworks.AsNoTracking().AnyAsync(row => row.WorkspaceId == workspaceId && row.Id == targetId, cancellationToken),
            InfrastructureObjectKind.Volume => db.InfrastructureVolumes.AsNoTracking().AnyAsync(row => row.WorkspaceId == workspaceId && row.Id == targetId, cancellationToken),
            InfrastructureObjectKind.Database => db.InfrastructureDatabases.AsNoTracking().AnyAsync(row => row.WorkspaceId == workspaceId && row.Id == targetId, cancellationToken),
            InfrastructureObjectKind.Deployment => db.DeploymentReferences.AsNoTracking().AnyAsync(row => row.WorkspaceId == workspaceId && row.Id == targetId, cancellationToken),
            InfrastructureObjectKind.Backup => db.BackupCoverages.AsNoTracking().AnyAsync(row => row.WorkspaceId == workspaceId && row.Id == targetId, cancellationToken),
            _ => Task.FromResult(false)
        };

    public void AddEditorialProfile(EditorialProfile profile) => db.EditorialProfiles.Add(profile);

    public Task<ManualOverride?> FindOverrideAsync(
        Guid workspaceId, InfrastructureObjectKind targetKind, Guid targetId, string fieldName, CancellationToken cancellationToken) =>
        db.ManualOverrides.FirstOrDefaultAsync(
            row => row.WorkspaceId == workspaceId && row.TargetKind == targetKind
                && row.TargetId == targetId && row.FieldName == fieldName,
            cancellationToken);

    public void AddOverride(ManualOverride manualOverride) => db.ManualOverrides.Add(manualOverride);

    public async Task RemoveOverrideAsync(Guid workspaceId, Guid overrideId, CancellationToken cancellationToken)
    {
        var manualOverride = await db.ManualOverrides.FirstOrDefaultAsync(
            row => row.WorkspaceId == workspaceId && row.Id == overrideId, cancellationToken);
        if (manualOverride is null)
        {
            throw new KeyNotFoundException();
        }

        db.ManualOverrides.Remove(manualOverride);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            db.ChangeTracker.Clear();
            var id = ex.Entries.Count > 0 && ex.Entries[0].Entity is EditorialProfile profile ? profile.Id : Guid.Empty;
            throw new ConcurrencyConflictException(id);
        }
    }

    public async Task<string?> GetEditorialETagAsync(Guid profileId, CancellationToken cancellationToken)
    {
        var xmin = await db.EditorialProfiles.AsNoTracking()
            .Where(profile => profile.Id == profileId)
            .Select(profile => (uint?)EF.Property<uint>(profile, "xmin"))
            .FirstOrDefaultAsync(cancellationToken);
        return xmin?.ToString(CultureInfo.InvariantCulture);
    }

    private async Task<IReadOnlyList<InfrastructureServiceGraph>> BuildGraphsAsync(
        Guid workspaceId, IReadOnlyList<InfrastructureService> services, CancellationToken cancellationToken)
    {
        var ids = services.Select(service => service.Id).ToArray();
        var profiles = await db.EditorialProfiles.AsNoTracking()
            .Where(profile => profile.WorkspaceId == workspaceId
                && profile.TargetKind == InfrastructureObjectKind.Service && ids.Contains(profile.TargetId))
            .ToDictionaryAsync(profile => profile.TargetId, cancellationToken);
        var profileEtags = await db.EditorialProfiles.AsNoTracking()
            .Where(profile => profile.WorkspaceId == workspaceId
                && profile.TargetKind == InfrastructureObjectKind.Service && ids.Contains(profile.TargetId))
            .Select(profile => new { profile.TargetId, Xmin = EF.Property<uint>(profile, "xmin") })
            .ToDictionaryAsync(row => row.TargetId, row => row.Xmin.ToString(CultureInfo.InvariantCulture), cancellationToken);
        var overrides = await db.ManualOverrides.AsNoTracking()
            .Where(row => row.WorkspaceId == workspaceId && row.TargetKind == InfrastructureObjectKind.Service && ids.Contains(row.TargetId))
            .ToListAsync(cancellationToken);
        var components = await db.ServiceComponents.AsNoTracking().Where(row => ids.Contains(row.ServiceId)).ToListAsync(cancellationToken);
        var endpoints = await db.InfrastructureEndpoints.AsNoTracking().Where(row => ids.Contains(row.ServiceId)).ToListAsync(cancellationToken);
        var networks = await db.InfrastructureNetworks.AsNoTracking().Where(row => ids.Contains(row.ServiceId)).ToListAsync(cancellationToken);
        var volumes = await db.InfrastructureVolumes.AsNoTracking().Where(row => ids.Contains(row.ServiceId)).ToListAsync(cancellationToken);
        var databases = await db.InfrastructureDatabases.AsNoTracking().Where(row => ids.Contains(row.ServiceId)).ToListAsync(cancellationToken);
        var dependencies = await db.ServiceDependencies.AsNoTracking().Where(row => ids.Contains(row.ServiceId)).ToListAsync(cancellationToken);
        var health = await db.HealthObservations.AsNoTracking().Where(row => ids.Contains(row.ServiceId)).ToListAsync(cancellationToken);
        var deployments = await db.DeploymentReferences.AsNoTracking().Where(row => ids.Contains(row.ServiceId)).ToListAsync(cancellationToken);
        var backups = await db.BackupCoverages.AsNoTracking().Where(row => ids.Contains(row.ServiceId)).ToListAsync(cancellationToken);

        return services.Select(service => new InfrastructureServiceGraph(
            service,
            profiles.GetValueOrDefault(service.Id),
            profileEtags.GetValueOrDefault(service.Id) ?? "0",
            overrides.Where(row => row.TargetId == service.Id).ToArray(),
            components.Where(row => row.ServiceId == service.Id).ToArray(),
            endpoints.Where(row => row.ServiceId == service.Id).ToArray(),
            networks.Where(row => row.ServiceId == service.Id).ToArray(),
            volumes.Where(row => row.ServiceId == service.Id).ToArray(),
            databases.Where(row => row.ServiceId == service.Id).ToArray(),
            dependencies.Where(row => row.ServiceId == service.Id).ToArray(),
            health.Where(row => row.ServiceId == service.Id).OrderByDescending(row => row.ObservedAt).ToArray(),
            deployments.Where(row => row.ServiceId == service.Id).ToArray(),
            backups.Where(row => row.ServiceId == service.Id).ToArray())).ToArray();
    }

    private static async Task SynchronizeFactsAsync<TEntity, TInput>(
        DbSet<TEntity> set,
        Guid workspaceId,
        Guid serviceId,
        Guid snapshotId,
        DateTimeOffset observedAt,
        IReadOnlyList<TInput> inputs,
        Func<TInput, string> sourceKey,
        Func<TInput, TEntity> create,
        Action<TEntity, TInput> refresh,
        CancellationToken cancellationToken)
        where TEntity : ServiceFactEntity
    {
        _ = snapshotId;
        _ = observedAt;
        var existing = await set.Where(entity => entity.WorkspaceId == workspaceId && entity.ServiceId == serviceId)
            .ToDictionaryAsync(entity => entity.SourceKey, StringComparer.Ordinal, cancellationToken);
        var observedKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var input in inputs)
        {
            var key = sourceKey(input).Trim();
            if (!observedKeys.Add(key))
            {
                throw new InvalidOperationException($"Duplicate source fact key '{key}' for service {serviceId}.");
            }

            if (!existing.TryGetValue(key, out var entity))
            {
                entity = create(input);
                set.Add(entity);
            }

            refresh(entity, input);
        }

        set.RemoveRange(existing.Values.Where(entity => !observedKeys.Contains(entity.SourceKey)));
    }

    private static List<string> HostChangedFields(InfrastructureHost host, InventoryHostInput input)
    {
        var changed = new List<string>();
        AddIfDifferent(changed, "hostname", host.Hostname, input.Hostname);
        AddIfDifferent(changed, "operatingSystem", host.OperatingSystem, input.OperatingSystem);
        AddIfDifferent(changed, "kernelVersion", host.KernelVersion, input.KernelVersion);
        AddIfDifferent(changed, "architecture", host.Architecture, input.Architecture);
        if (host.LogicalCpuCount != Math.Max(0, input.LogicalCpuCount)) changed.Add("logicalCpuCount");
        if (host.TotalMemoryBytes != Math.Max(0, input.TotalMemoryBytes)) changed.Add("totalMemoryBytes");
        if (host.Presence == InventoryPresence.Missing) changed.Add("presence");
        return changed;
    }

    private static List<string> ServiceChangedFields(InfrastructureService service, InventoryServiceInput input)
    {
        var changed = new List<string>();
        AddIfDifferent(changed, "detectedName", service.DetectedName, input.DetectedName);
        AddIfDifferent(changed, "runtimeKind", service.RuntimeKind, input.RuntimeKind);
        AddIfDifferent(changed, "runtimeStatus", service.RuntimeStatus, input.RuntimeStatus);
        AddIfDifferent(changed, "imageReference", service.ImageReference, input.ImageReference);
        AddIfDifferent(changed, "imageDigest", service.ImageDigest, input.ImageDigest);
        AddIfDifferent(changed, "runtimeUser", service.RuntimeUser, input.RuntimeUser);
        if (service.Health != input.Health) changed.Add("health");
        if (service.ReadOnlyRootFilesystem != input.ReadOnlyRootFilesystem) changed.Add("readOnlyRootFilesystem");
        if (service.NoNewPrivileges != input.NoNewPrivileges) changed.Add("noNewPrivileges");
        if (service.Privileged != input.Privileged) changed.Add("privileged");
        if (service.Presence == InventoryPresence.Missing) changed.Add("presence");
        return changed;
    }

    private static void AddIfDifferent(List<string> changed, string field, string current, string? incoming)
    {
        if (!string.Equals(current, incoming?.Trim() ?? string.Empty, StringComparison.Ordinal))
        {
            changed.Add(field);
        }
    }
}

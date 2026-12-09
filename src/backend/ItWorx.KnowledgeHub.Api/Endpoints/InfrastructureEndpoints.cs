using System.Security.Claims;
using System.Text.Json;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Knowledge;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Infrastructure;
using ItWorx.KnowledgeHub.Application.Infrastructure.UseCases;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Contracts.Infrastructure;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

public static class InfrastructureEndpoints
{
    public static IEndpointRouteBuilder MapInfrastructureEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/infrastructure").WithTags("Infrastructure");

        group.MapGet("/overview", GetOverviewAsync)
            .RequireContentAccess(WorkspaceRole.Reader, Scopes.InfrastructureRead);
        group.MapGet("/services", ListServicesAsync)
            .RequireContentAccess(WorkspaceRole.Reader, Scopes.InfrastructureRead);
        group.MapGet("/storage", ListStorageAsync)
            .RequireContentAccess(WorkspaceRole.Reader, Scopes.InfrastructureRead);
        group.MapGet("/services/{serviceId:guid}", GetServiceAsync)
            .RequireContentAccess(WorkspaceRole.Reader, Scopes.InfrastructureRead);
        group.MapGet("/changes", ListChangesAsync)
            .RequireContentAccess(WorkspaceRole.Reader, Scopes.InfrastructureRead);
        group.MapGet("/overrides/catalog", GetManualOverrideCatalogAsync)
            .RequireContentAccess(WorkspaceRole.Reader, Scopes.InfrastructureRead);

        group.MapPut("/services/{serviceId:guid}/editorial-profile", UpdateEditorialProfileAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.InfrastructureWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();
        group.MapPost("/services/{serviceId:guid}/overrides", SetOverrideAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.InfrastructureWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();
        // Generic sibling of the route above (V2-R5, docs/adr/ADR-029-v2-r5-final-
        // hardening.md): corrects a fact for any InfrastructureObjectKind (Host,
        // Network, Volume, Database, Endpoint, Component, Deployment, Backup), not
        // only a Service reached through its own nested route.
        group.MapPost("/overrides", SetGenericOverrideAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.InfrastructureWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();
        group.MapPost("/services/{serviceId:guid}/review", ReviewServiceAsync)
            .RequireContentAccess(WorkspaceRole.Administrator, Scopes.InfrastructureWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();
        group.MapDelete("/overrides/{overrideId:guid}", RemoveOverrideAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.InfrastructureWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();
        group.MapPost("/inventory/snapshots", SynchronizeAsync)
            .RequireContentAccess(WorkspaceRole.Administrator, Scopes.InfrastructureWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .AddEndpointFilter<IdempotencyEndpointFilter>();
        group.MapPost("/inventory/curated-package", ImportCuratedPackageAsync)
            .RequireContentAccess(WorkspaceRole.Administrator, Scopes.InfrastructureWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .AddEndpointFilter<IdempotencyEndpointFilter>();

        return app;
    }

    private static async Task<IResult> GetOverviewAsync(
        IWorkspaceRepository workspaces,
        GetInfrastructureOverviewUseCase useCase,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return Results.Ok(new InfrastructureOverviewResponse(null, [], 0, 0, 0, 0, 0));
        }

        var overview = await useCase.ExecuteAsync(workspaceId.Value, cancellationToken);
        return Results.Ok(new InfrastructureOverviewResponse(
            overview.LatestSnapshot is null ? null : ToSnapshot(overview.LatestSnapshot),
            overview.Hosts.Select(ToHost).ToArray(), overview.ServiceCount, overview.ProposedServiceCount,
            overview.MissingServiceCount, overview.UnhealthyServiceCount, overview.UnprotectedServiceCount));
    }

    private static async Task<IResult> ListServicesAsync(
        IWorkspaceRepository workspaces,
        ListInfrastructureServiceSummariesUseCase useCase,
        [FromQuery] bool? includeHidden,
        [FromQuery] bool? favoritesOnly,
        [FromQuery] Guid? projectId,
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return Results.Ok(new InfrastructureServiceListResponse([], null, 0));
        }

        var page = await useCase.ExecuteAsync(
            workspaceId.Value, includeHidden ?? false, favoritesOnly ?? false, projectId, search, status, cursor, limit ?? 50, cancellationToken);
        return Results.Ok(
            new InfrastructureServiceListResponse(
                page.Items.Select(ToSummary).ToArray(), page.NextCursor, page.TotalCount));
    }

    private static async Task<IResult> ListStorageAsync(
        IWorkspaceRepository workspaces,
        ListInfrastructureVolumesUseCase useCase,
        [FromQuery] string? search,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return Results.Ok(new InfrastructureStorageListResponse([], null));
        }

        var page = await useCase.ExecuteAsync(workspaceId.Value, search, cursor, limit ?? 50, cancellationToken);
        var items = page.Items.Select(row => new InfrastructureStorageRow(
            row.Volume.Id, row.Service.Id, row.ServiceDisplayName, row.Volume.Name, row.Volume.MountPath,
            row.Volume.StorageClass, row.Volume.ReadOnly, row.Volume.SizeBytes, Provenance(row.Volume))).ToArray();
        return Results.Ok(new InfrastructureStorageListResponse(items, page.NextCursor));
    }

    private static async Task<IResult> GetServiceAsync(
        Guid serviceId,
        IWorkspaceRepository workspaces,
        GetInfrastructureServiceUseCase useCase,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        var graph = workspaceId is null
            ? null
            : await useCase.ExecuteAsync(workspaceId.Value, serviceId, cancellationToken);
        if (graph is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(graph.EditorialETag);
        return Results.Ok(ToDetail(graph));
    }

    private static async Task<IResult> ListChangesAsync(
        IWorkspaceRepository workspaces,
        ListInfrastructureChangesUseCase useCase,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return Results.Ok(Array.Empty<InventoryChangeResponse>());
        }

        var changes = await useCase.ExecuteAsync(workspaceId.Value, limit ?? 100, cancellationToken);
        return Results.Ok(changes.Select(change => new InventoryChangeResponse(
            change.Id, change.SnapshotId, change.TargetKind.ToString(), change.TargetId,
            change.SourceKey, change.ChangeKind.ToString(), change.ChangedFields, change.RecordedAt)).ToArray());
    }

    private static IResult GetManualOverrideCatalogAsync([FromQuery] string? targetKind)
    {
        if (!Enum.TryParse<InfrastructureObjectKind>(targetKind ?? "Service", true, out var kind) || !Enum.IsDefined(kind))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation,
                detail: "Onbekend objecttype.");
        }

        var fields = ItWorx.KnowledgeHub.Application.Infrastructure.Validation.ManualOverrideCatalog.FieldsFor(kind)
            .Select(field => new ManualOverrideFieldCatalogEntry(
                field.FieldName, field.DisplayLabel, field.ValueKind.ToString(), field.MaxStringLength, field.AllowedEnumValues))
            .ToArray();
        return Results.Ok(new ManualOverrideFieldCatalogResponse(kind.ToString(), fields));
    }

    private static async Task<IResult> UpdateEditorialProfileAsync(
        Guid serviceId,
        [FromBody] UpdateEditorialProfileRequest request,
        IWorkspaceRepository workspaces,
        UpdateInfrastructureEditorialProfileUseCase updateUseCase,
        GetInfrastructureServiceUseCase getUseCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        var expectedETag = ETagHelper.FromHeaderValue(httpContext.Request.Headers.IfMatch);
        if (workspaceId is null || expectedETag is null)
        {
            return Results.Problem(
                statusCode: expectedETag is null ? StatusCodes.Status428PreconditionRequired : StatusCodes.Status404NotFound,
                type: expectedETag is null ? ProblemTypes.Validation : ProblemTypes.NotFound);
        }

        var result = await updateUseCase.ExecuteAsync(
            new UpdateInfrastructureEditorialProfileCommand(
                workspaceId.Value, InfrastructureObjectKind.Service, serviceId,
                request.DisplayName, request.Summary, request.Category, request.Purpose, request.OwnerId, request.ProjectId,
                request.RepositoryUrl, request.LiveUrl, request.BackupStatus, request.MonitoringUrl,
                request.MaintenanceNotes, request.KnownRisks, request.UpdateProcedure, request.RollbackProcedure,
                request.Tags, request.IsFavorite, request.IsHidden, request.IsArchived, expectedETag,
                CurrentUserId(principal), CorrelationId(httpContext)),
            cancellationToken);
        if (result.Status != OperationStatus.Success)
        {
            return ToProblem(result.Status, result.Errors);
        }

        var graph = await getUseCase.ExecuteAsync(workspaceId.Value, serviceId, cancellationToken);
        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(graph!.EditorialETag);
        return Results.Ok(ToDetail(graph));
    }

    private static async Task<IResult> SetOverrideAsync(
        Guid serviceId,
        [FromBody] SetManualOverrideRequest request,
        IWorkspaceRepository workspaces,
        SetManualOverrideUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        var result = await useCase.ExecuteAsync(
            new SetManualOverrideCommand(
                workspaceId.Value, InfrastructureObjectKind.Service, serviceId, request.FieldName,
                request.Value.GetRawText(), request.Reason, CurrentUserId(principal), CorrelationId(httpContext)),
            cancellationToken);
        return result.Status == OperationStatus.Success
            ? Results.Ok(new { id = result.Value })
            : ToProblem(result.Status, result.Errors);
    }

    private static async Task<IResult> SetGenericOverrideAsync(
        [FromBody] SetInfrastructureOverrideRequest request,
        IWorkspaceRepository workspaces,
        SetManualOverrideUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        if (!Enum.TryParse<InfrastructureObjectKind>(request.TargetKind, true, out var targetKind) || !Enum.IsDefined(targetKind))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation,
                detail: "Onbekend objecttype.");
        }

        var result = await useCase.ExecuteAsync(
            new SetManualOverrideCommand(
                workspaceId.Value, targetKind, request.TargetId, request.FieldName,
                request.Value.GetRawText(), request.Reason, CurrentUserId(principal), CorrelationId(httpContext)),
            cancellationToken);
        return result.Status == OperationStatus.Success
            ? Results.Ok(new { id = result.Value })
            : ToProblem(result.Status, result.Errors);
    }

    private static async Task<IResult> RemoveOverrideAsync(
        Guid overrideId,
        IWorkspaceRepository workspaces,
        RemoveManualOverrideUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        var result = await useCase.ExecuteAsync(
            workspaceId.Value, overrideId, CurrentUserId(principal), CorrelationId(httpContext), cancellationToken);
        return result.Status == OperationStatus.Success ? Results.NoContent() : ToProblem(result.Status, result.Errors);
    }

    private static async Task<IResult> ReviewServiceAsync(
        Guid serviceId,
        [FromBody] ReviewInfrastructureServiceRequest request,
        IWorkspaceRepository workspaces,
        ReviewInfrastructureServiceUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        if (!Enum.TryParse<InfrastructureServiceReviewDecision>(request.Decision, true, out var decision)
            || !Enum.IsDefined(decision))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: ProblemTypes.Validation,
                detail: "Beslissing moet 'Accept' of 'Reject' zijn.");
        }

        var result = await useCase.ExecuteAsync(
            new ReviewInfrastructureServiceCommand(
                workspaceId.Value, serviceId, decision, request.Reason,
                CurrentUserId(principal), CorrelationId(httpContext)),
            cancellationToken);
        return result.Status == OperationStatus.Success
            ? Results.Ok(new ReviewInfrastructureServiceResponse(serviceId, result.Value.ToString()))
            : ToProblem(result.Status, result.Errors);
    }

    private static async Task<IResult> SynchronizeAsync(
        [FromBody] SynchronizeInventoryRequest request,
        IWorkspaceRepository workspaces,
        SynchronizeInfrastructureInventoryUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        InventorySnapshotInput snapshot;
        try
        {
            snapshot = ToSnapshotInput(request);
        }
        catch (ArgumentException exception)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation, detail: exception.Message);
        }

        var actorId = CurrentActorId(principal);
        var result = await useCase.ExecuteAsync(
            new SynchronizeInfrastructureInventoryCommand(
                workspaceId.Value, snapshot, actorId,
                principal.Identity?.AuthenticationType == ServiceTokenAuthenticationDefaults.Scheme
                    ? AuditActorKind.ServiceAccount : AuditActorKind.User,
                principal.Identity?.AuthenticationType == ServiceTokenAuthenticationDefaults.Scheme ? "service-token" : "web",
                CorrelationId(httpContext)),
            cancellationToken);
        if (result.Status != OperationStatus.Success)
        {
            return ToProblem(result.Status, result.Errors);
        }

        var sync = result.Value!;
        return Results.Ok(new InventorySyncResponse(
            sync.SnapshotId, sync.AlreadyImported, sync.AddedServices, sync.UpdatedServices, sync.MissingServices,
            sync.PreservedEditorialProfiles, sync.PreservedOverrides));
    }

    private static async Task<IResult> ImportCuratedPackageAsync(
        [FromBody] ImportCuratedInventoryRequest request,
        IWorkspaceRepository workspaces,
        ImportCuratedInventoryPackageUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        InventorySnapshotInput snapshot;
        try
        {
            snapshot = ToSnapshotInput(request.Inventory);
        }
        catch (ArgumentException exception)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: ProblemTypes.Validation,
                detail: exception.Message);
        }

        var profiles = (request.Services ?? []).Select(profile => new CuratedServiceProfileInput(
            profile.SourceKey, profile.DisplayName, profile.Summary, profile.Category, profile.Purpose,
            profile.RepositoryUrl, profile.LiveUrl, profile.Tags ?? [], profile.Reviewed, profile.Archived)).ToArray();
        var result = await useCase.ExecuteAsync(
            new ImportCuratedInventoryPackageCommand(
                workspaceId.Value, snapshot, profiles, CurrentUserId(principal), CorrelationId(httpContext)),
            cancellationToken);
        if (result.Status != OperationStatus.Success)
        {
            return ToProblem(result.Status, result.Errors);
        }

        var imported = result.Value!;
        var sync = imported.Inventory;
        return Results.Ok(new ImportCuratedInventoryResponse(
            new InventorySyncResponse(
                sync.SnapshotId, sync.AlreadyImported, sync.AddedServices, sync.UpdatedServices,
                sync.MissingServices, sync.PreservedEditorialProfiles, sync.PreservedOverrides),
            imported.CreatedEditorialProfiles, imported.ConfirmedServices, imported.ArchivedServices));
    }

    private static InventorySnapshotInput ToSnapshotInput(SynchronizeInventoryRequest request) =>
        new(
            request.SourceKey, request.SourceHash, request.CapturedAt,
            (request.Hosts ?? []).Select(host => new InventoryHostInput(
                host.SourceKey, host.Hostname, host.OperatingSystem, host.KernelVersion,
                host.Architecture, host.LogicalCpuCount, host.TotalMemoryBytes)).ToArray(),
            (request.Services ?? []).Select(ToServiceInput).ToArray());

    private static InventoryServiceInput ToServiceInput(InventoryServiceRequest service) =>
        new(
            service.SourceKey, service.HostSourceKey, service.DetectedName, service.RuntimeKind, service.RuntimeStatus,
            ParseEnum<HealthState>(service.Health, "health"), service.ImageReference, service.ImageDigest, service.RuntimeUser,
            service.ReadOnlyRootFilesystem, service.NoNewPrivileges, service.Privileged,
            ParseEnum<FactConfidence>(service.Confidence, "confidence"),
            (service.Components ?? []).Select(item => new InventoryComponentInput(
                item.SourceKey, item.Name, item.Kind, item.RuntimeId, item.Status, item.ImageReference,
                ParseEnum<FactConfidence>(item.Confidence, "component confidence"))).ToArray(),
            (service.Endpoints ?? []).Select(item => new InventoryEndpointInput(
                item.SourceKey, item.Scheme, item.Host, item.PublishedPort, item.TargetPort, item.Url, item.IsPublic,
                ParseEnum<FactConfidence>(item.Confidence, "endpoint confidence"))).ToArray(),
            (service.Networks ?? []).Select(item => new InventoryNetworkInput(
                item.SourceKey, item.Name, item.Driver, item.Scope, item.Internal,
                ParseEnum<FactConfidence>(item.Confidence, "network confidence"))).ToArray(),
            (service.Volumes ?? []).Select(item => new InventoryVolumeInput(
                item.SourceKey, item.Name, item.MountPath, item.StorageClass, item.ReadOnly, item.SizeBytes,
                ParseEnum<FactConfidence>(item.Confidence, "volume confidence"))).ToArray(),
            (service.Databases ?? []).Select(item => new InventoryDatabaseInput(
                item.SourceKey, item.Name, item.Engine, item.Version, item.Host, item.Port, item.HostPortPublished,
                ParseEnum<FactConfidence>(item.Confidence, "database confidence"))).ToArray(),
            (service.Dependencies ?? []).Select(item => new InventoryDependencyInput(
                item.SourceKey, item.DependsOnSourceKey, item.Kind,
                ParseEnum<FactConfidence>(item.Confidence, "dependency confidence"))).ToArray(),
            (service.HealthObservations ?? []).Select(item => new InventoryHealthInput(
                item.SourceKey, ParseEnum<HealthState>(item.State, "health state"), item.CheckKind,
                item.ResponseTimeMilliseconds, ParseEnum<FactConfidence>(item.Confidence, "health confidence"))).ToArray(),
            (service.Deployments ?? []).Select(item => new InventoryDeploymentInput(
                item.SourceKey, item.RepositoryUrl, item.Commit, item.ImageReference, item.ImageDigest, item.DeployedAt,
                ParseEnum<FactConfidence>(item.Confidence, "deployment confidence"))).ToArray(),
            (service.Backups ?? []).Select(item => new InventoryBackupInput(
                item.SourceKey, item.Method, item.Schedule, item.LastSuccessfulAt, item.RestoreTested,
                ParseEnum<FactConfidence>(item.Confidence, "backup confidence"))).ToArray());

    private static T ParseEnum<T>(string value, string field) where T : struct, Enum
    {
        if (!Enum.TryParse<T>(value, true, out var parsed) || !Enum.IsDefined(parsed))
        {
            throw new ArgumentException($"Ongeldige waarde voor {field}.", field);
        }

        return parsed;
    }

    private static InventorySnapshotSummary ToSnapshot(InventorySnapshot snapshot) =>
        new(snapshot.Id, snapshot.SourceKey, snapshot.SourceHash, snapshot.CapturedAt, snapshot.ImportedAt, snapshot.HostCount, snapshot.ServiceCount);

    private static InfrastructureHostSummary ToHost(InfrastructureHost host) =>
        new(host.Id, host.SourceKey, host.Hostname, host.OperatingSystem, host.KernelVersion, host.Architecture,
            host.LogicalCpuCount, host.TotalMemoryBytes, host.Presence.ToString(), host.LastSeenAt);

    private static InfrastructureServiceSummary ToSummary(InfrastructureServiceGraph graph) =>
        ToSummary(
            graph.Service, graph.EditorialProfile, graph.Components.Count, graph.Endpoints.Count,
            graph.Volumes.Count, graph.Databases.Count);

    private static InfrastructureServiceSummary ToSummary(InfrastructureServiceSummaryRow row) =>
        ToSummary(row.Service, row.EditorialProfile, row.ProjectName, row.PrimaryEndpointUrl, row.ComponentCount, row.EndpointCount, row.VolumeCount, row.DatabaseCount);

    private static InfrastructureServiceSummary ToSummary(
        InfrastructureService service, EditorialProfile? profile,
        int componentCount, int endpointCount, int volumeCount, int databaseCount) =>
        ToSummary(service, profile, null, null, componentCount, endpointCount, volumeCount, databaseCount);

    private static InfrastructureServiceSummary ToSummary(
        InfrastructureService service, EditorialProfile? profile, string? projectName, string? primaryEndpointUrl,
        int componentCount, int endpointCount, int volumeCount, int databaseCount) =>
        new(
            service.Id, service.SourceKey,
            string.IsNullOrWhiteSpace(profile?.DisplayName) ? service.DetectedName : profile.DisplayName,
            service.DetectedName, profile?.Category ?? string.Empty, profile?.Summary ?? string.Empty,
            service.RuntimeKind, service.RuntimeStatus, service.Health.ToString(), service.Presence.ToString(),
            service.Confidence.ToString(), service.ImageReference, profile?.ProjectId, projectName,
            profile?.BackupStatus ?? string.Empty, primaryEndpointUrl, profile?.IsFavorite ?? false,
            profile?.IsHidden ?? false, componentCount, endpointCount, volumeCount, databaseCount, service.LastSeenAt);

    private static InfrastructureServiceDetail ToDetail(InfrastructureServiceGraph graph) =>
        new(
            ToSummary(graph), graph.EditorialProfile is null ? null : ToEditorial(graph.EditorialProfile, graph.EditorialETag),
            graph.EditorialETag, graph.Overrides.Select(ToOverride).ToArray(),
            graph.Components.Select(row => new ServiceComponentResponse(
                row.Id, row.Name, row.Kind, row.RuntimeId, row.Status, row.ImageReference, Provenance(row))).ToArray(),
            graph.Endpoints.Select(row => new InfrastructureEndpointResponse(
                row.Id, row.Scheme, row.Host, row.PublishedPort, row.TargetPort, row.Url, row.IsPublic, Provenance(row))).ToArray(),
            graph.Networks.Select(row => new InfrastructureNetworkResponse(
                row.Id, row.Name, row.Driver, row.Scope, row.Internal, Provenance(row))).ToArray(),
            graph.Volumes.Select(row => new InfrastructureVolumeResponse(
                row.Id, row.Name, row.MountPath, row.StorageClass, row.ReadOnly, row.SizeBytes, Provenance(row))).ToArray(),
            graph.Databases.Select(row => new InfrastructureDatabaseResponse(
                row.Id, row.Name, row.Engine, row.Version, row.Host, row.Port, row.HostPortPublished, Provenance(row))).ToArray(),
            graph.Dependencies.Select(row => new ServiceDependencyResponse(
                row.Id, row.DependsOnServiceId, row.DependsOnSourceKey, row.Kind, Provenance(row))).ToArray(),
            graph.HealthObservations.Select(row => new HealthObservationResponse(
                row.Id, row.State.ToString(), row.CheckKind, row.ResponseTimeMilliseconds, Provenance(row))).ToArray(),
            graph.Deployments.Select(row => new DeploymentReferenceResponse(
                row.Id, row.RepositoryUrl, row.Commit, row.ImageReference, row.ImageDigest, row.DeployedAt, Provenance(row))).ToArray(),
            graph.Backups.Select(row => new BackupCoverageResponse(
                row.Id, row.Method, row.Schedule, row.LastSuccessfulAt, row.RestoreTested, Provenance(row))).ToArray());

    private static EditorialProfileResponse ToEditorial(EditorialProfile profile, string etag) =>
        new(profile.Id, profile.DisplayName, profile.Summary, profile.Category, profile.Purpose, profile.OwnerId, profile.ProjectId,
            profile.RepositoryUrl, profile.LiveUrl, profile.BackupStatus, profile.MonitoringUrl, profile.MaintenanceNotes,
            profile.KnownRisks, profile.UpdateProcedure, profile.RollbackProcedure, profile.Tags, profile.IsFavorite,
            profile.IsHidden, profile.IsArchived, profile.UpdatedAt, etag);

    private static ManualOverrideResponse ToOverride(ManualOverride manualOverride) =>
        new(manualOverride.Id, manualOverride.FieldName, JsonSerializer.Deserialize<JsonElement>(manualOverride.ValueJson),
            manualOverride.Reason, manualOverride.CreatedBy, manualOverride.UpdatedAt);

    private static FactProvenance Provenance(ServiceFactEntity fact) =>
        new(fact.SourceKey, fact.Confidence.ToString(), fact.LastSnapshotId, fact.ObservedAt);

    private static IResult ToProblem(OperationStatus status, IReadOnlyList<string> errors) => status switch
    {
        OperationStatus.NotFound => Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound),
        OperationStatus.ConcurrencyConflict => Results.Problem(
            statusCode: StatusCodes.Status412PreconditionFailed, type: ProblemTypes.ConcurrencyConflict),
        _ => Results.Problem(
            statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation,
            detail: string.Join(" ", errors))
    };

    private static Guid CurrentUserId(ClaimsPrincipal principal) =>
        CurrentActorId(principal) ?? throw new InvalidOperationException("Authenticated user has no valid subject identifier.");

    private static Guid? CurrentActorId(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private static string? CorrelationId(HttpContext context) =>
        context.Items[CorrelationIdMiddleware.ItemKey] as string;
}

using System.Globalization;
using System.Security.Claims;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Sources;
using ItWorx.KnowledgeHub.Contracts.Sources;
using ItWorx.KnowledgeHub.Domain.Sources;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

public static class DataSourcesEndpoints
{
    public static IEndpointRouteBuilder MapDataSourcesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/data-sources").WithTags("DataSources").RequireAuthorization(AuthorizationPolicies.RequireAdministrator);
        group.MapGet("", async (DataSourceUseCases useCases, IWorkspaceRepository workspaces, TimeProvider clock, [FromQuery] Guid? cursor, [FromQuery] int? limit, CancellationToken cancellationToken) =>
        {
            var workspace = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
            if (workspace is null) return Results.NotFound();
            var pageSize = Math.Clamp(limit ?? 50, 1, 100);
            var rows = await useCases.ListAsync(workspace.Value, cursor, pageSize + 1, cancellationToken);
            var items = rows.Take(pageSize).Select(source => ToResponse(source, clock.GetUtcNow())).ToArray();
            return Results.Ok(new DataSourceListResponse(items, rows.Count > pageSize ? items[^1].Id.ToString() : null));
        });
        group.MapPost("", async (RegisterDataSourceRequest request, DataSourceUseCases useCases, IWorkspaceRepository workspaces, HttpContext context, TimeProvider clock, CancellationToken cancellationToken) =>
        {
            var workspace = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
            if (workspace is null) return Results.NotFound();
            var result = await useCases.RegisterAsync(workspace.Value, request.SourceKey, request.DisplayName, request.Kind, request.ExpectedIntervalHours, Actor(context), Correlation(context), cancellationToken);
            return Result(result, context, clock);
        }).AddEndpointFilter<AntiforgeryEndpointFilter>();
        group.MapPut("/{id:guid}", async (Guid id, ConfigureDataSourceRequest request, DataSourceUseCases useCases, IWorkspaceRepository workspaces, HttpContext context, TimeProvider clock, CancellationToken cancellationToken) =>
        {
            if (!Expected(context, out var expected)) return Results.Problem(statusCode: 428, title: "If-Match is verplicht.");
            var workspace = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
            if (workspace is null) return Results.NotFound();
            return Result(await useCases.ConfigureAsync(workspace.Value, id, expected, request.DisplayName, request.Enabled, request.ExpectedIntervalHours, Actor(context), Correlation(context), cancellationToken), context, clock);
        }).AddEndpointFilter<AntiforgeryEndpointFilter>();
        group.MapPost("/{id:guid}/observations", async (Guid id, ReportDataSourceRequest request, DataSourceUseCases useCases, IWorkspaceRepository workspaces, HttpContext context, TimeProvider clock, CancellationToken cancellationToken) =>
        {
            if (!Expected(context, out var expected)) return Results.Problem(statusCode: 428, title: "If-Match is verplicht.");
            var workspace = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
            if (workspace is null) return Results.NotFound();
            return Result(await useCases.ReportAsync(workspace.Value, id, expected, request.Success, request.RecordCount, request.ErrorCode, request.CorrelationId, Actor(context), Correlation(context), cancellationToken), context, clock);
        }).AddEndpointFilter<AntiforgeryEndpointFilter>();
        return app;
    }

    private static bool Expected(HttpContext context, out string value)
    {
        var header = context.Request.Headers.IfMatch.ToString();
        value = header.Length > 2 && header.StartsWith('"') && header.EndsWith('"') ? header[1..^1] : "";
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var version) && version > 0;
    }
    private static Guid Actor(HttpContext context) => Guid.Parse(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private static string? Correlation(HttpContext context) => context.Items[CorrelationIdMiddleware.ItemKey] as string;
    private static IResult Result(OperationResultValue<DataSource> result, HttpContext context, TimeProvider clock)
    {
        if (result.Status == OperationStatus.NotFound) return Results.NotFound();
        if (result.Status == OperationStatus.ConcurrencyConflict) return Results.Problem(statusCode: 412, title: "De bron is gewijzigd; laad de actuele versie.");
        if (result.Status != OperationStatus.Success) return Results.Problem(statusCode: 400, title: "Ongeldige bronconfiguratie.");
        var response = ToResponse(result.Value!, clock.GetUtcNow());
        context.Response.Headers.ETag = $"\"{response.ETag}\"";
        return Results.Ok(response);
    }
    private static DataSourceResponse ToResponse(DataSource source, DateTimeOffset now) => new(source.Id, source.SourceKey, source.DisplayName, source.Kind.ToString(), source.Enabled,
        source.GetState(now), source.LastAttemptAt is null ? "Unknown" : source.LastErrorCode == "authentication" ? "NeedsAuthorization" : "Reported",
        "External", source.ExpectedIntervalHours, source.LastAttemptAt, source.LastSuccessAt, source.LastFailureAt, source.DataObservedAt, source.RecordCount,
        source.LastErrorCode, source.LastCorrelationId, source.Version.ToString(CultureInfo.InvariantCulture), ["configure", "record-observation"]);
}

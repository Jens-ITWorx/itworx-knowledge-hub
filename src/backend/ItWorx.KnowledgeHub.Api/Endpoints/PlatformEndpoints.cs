using System.Globalization;
using System.Security.Claims;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Knowledge;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Platform;
using ItWorx.KnowledgeHub.Application.Platform.UseCases;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Contracts.Platform;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Platform;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

public static class PlatformEndpoints
{
    public static IEndpointRouteBuilder MapPlatformEndpoints(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/v1/me")
            .WithTags("Preferences")
            .RequireAuthorization(AuthorizationPolicies.RequireReader);

        me.MapGet("/preferences", GetUserPreferencesAsync);
        me.MapPut("/preferences", UpdateUserPreferencesAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        var settings = app.MapGroup("/api/v1/admin/platform-settings")
            .WithTags("Admin")
            .RequireAuthorization(AuthorizationPolicies.RequireAdministrator);

        settings.MapGet("", GetPlatformSettingsAsync);
        settings.MapPut("", UpdatePlatformSettingsAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        return app;
    }

    private static async Task<Results<Ok<UserPreferencesResponse>, ProblemHttpResult>> GetUserPreferencesAsync(
        IWorkspaceRepository workspaces,
        GetUserPreferencesUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        var snapshot = await useCase.ExecuteAsync(workspaceId.Value, CurrentUserId(principal), cancellationToken);
        var response = ToUserPreferencesResponse(snapshot);
        context.Response.Headers.ETag = ETagHelper.ToHeaderValue(response.ETag);
        return TypedResults.Ok(response);
    }

    private static async Task<IResult> UpdateUserPreferencesAsync(
        [FromBody] UserPreferencesRequest? request,
        IWorkspaceRepository workspaces,
        UpdateUserPreferencesUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!TryGetExpectedVersion(context, out var expectedVersion, out var preconditionError))
        {
            return preconditionError!;
        }

        if (request is null)
        {
            return ValidationProblem("Voorkeuren ontbreken.");
        }

        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return NotFound();
        }

        var values = new UserPreferencesValues(
            request.Theme,
            request.Density,
            request.PrimaryNavigationCollapsed,
            request.ContextPanelOpen,
            request.NavigationOrder,
            request.DashboardWidgetOrder,
            request.HiddenDashboardWidgets,
            request.DefaultLandingPage,
            request.CatalogView,
            request.ContextPanelWidth,
            request.NavigationWidth,
            request.KnowledgeTreeWidth ?? UserPreferencesValues.UnspecifiedWidth);

        var result = await useCase.ExecuteAsync(
            new UpdateUserPreferencesCommand(workspaceId.Value, CurrentUserId(principal), expectedVersion, values),
            cancellationToken);

        if (result.Status == UpdateUserPreferencesStatus.PreconditionFailed)
        {
            return ConcurrencyProblem("De voorkeuren zijn sinds de laatste lezing gewijzigd.");
        }
        if (result.Status == UpdateUserPreferencesStatus.ValidationFailed)
        {
            return ValidationProblem(string.Join(" ", result.Errors));
        }

        var response = ToUserPreferencesResponse(result.Snapshot!);
        context.Response.Headers.ETag = ETagHelper.ToHeaderValue(response.ETag);
        return TypedResults.Ok(response);
    }

    private static async Task<Ok<PlatformSettingsResponse>> GetPlatformSettingsAsync(
        GetPlatformSettingsUseCase useCase,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var response = ToPlatformSettingsResponse(await useCase.ExecuteAsync(cancellationToken));
        context.Response.Headers.ETag = ETagHelper.ToHeaderValue(response.ETag);
        return TypedResults.Ok(response);
    }

    private static async Task<IResult> UpdatePlatformSettingsAsync(
        [FromBody] PlatformSettingsRequest? request,
        UpdatePlatformSettingsUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!TryGetExpectedVersion(context, out var expectedVersion, out var preconditionError))
        {
            return preconditionError!;
        }

        if (request is null || request.IngestionProposals is null
            || request.BackupPolicyExpectation is null || request.InventoryFreshnessPolicy is null)
        {
            return ValidationProblem("Platforminstellingen ontbreken of zijn onvolledig.");
        }

        var values = new PlatformSettingsValues(
            request.DisplayName,
            request.PrimaryLocale,
            request.TimeZone,
            new IngestionProposalPolicyValues(
                request.IngestionProposals.Enabled,
                request.IngestionProposals.MaximumSourceCount,
                request.IngestionProposals.MaximumSourceBytes,
                request.IngestionProposals.FailedRetryLimit),
            new BackupPolicyExpectationValues(
                request.BackupPolicyExpectation.ExpectedIntervalHours,
                request.BackupPolicyExpectation.ScheduleDescription,
                request.BackupPolicyExpectation.DailyRetentionCount,
                request.BackupPolicyExpectation.WeeklyRetentionCount,
                request.BackupPolicyExpectation.MonthlyRetentionCount,
                request.BackupPolicyExpectation.ProtectedBackupCount,
                request.BackupPolicyExpectation.RestoreVerificationMaxAgeDays),
            new InventoryFreshnessPolicyValues(request.InventoryFreshnessPolicy.WarningAfterHours));

        var result = await useCase.ExecuteAsync(
            new UpdatePlatformSettingsCommand(
                expectedVersion,
                CurrentUserId(principal),
                context.Items[CorrelationIdMiddleware.ItemKey] as string,
                values),
            cancellationToken);

        if (result.Status == UpdatePlatformSettingsStatus.PreconditionFailed)
        {
            return ConcurrencyProblem("De platforminstellingen zijn sinds de laatste lezing gewijzigd.");
        }
        if (result.Status == UpdatePlatformSettingsStatus.ValidationFailed)
        {
            return ValidationProblem(string.Join(" ", result.Errors));
        }

        var response = ToPlatformSettingsResponse(result.Snapshot!);
        context.Response.Headers.ETag = ETagHelper.ToHeaderValue(response.ETag);
        return TypedResults.Ok(response);
    }

    private static UserPreferencesResponse ToUserPreferencesResponse(UserPreferencesSnapshot snapshot)
    {
        var values = snapshot.Values;
        return new UserPreferencesResponse(
            1,
            snapshot.Version.ToString(CultureInfo.InvariantCulture),
            snapshot.IsDefault,
            values.Theme,
            values.Density,
            values.PrimaryNavigationCollapsed,
            values.ContextPanelOpen,
            values.NavigationOrder,
            values.DashboardWidgetOrder,
            values.HiddenDashboardWidgets,
            values.DefaultLandingPage,
            values.CatalogView,
            values.ContextPanelWidth,
            values.NavigationWidth,
            values.KnowledgeTreeWidth,
            snapshot.UpdatedAt);
    }

    private static PlatformSettingsResponse ToPlatformSettingsResponse(PlatformSettingsSnapshot snapshot)
    {
        var values = snapshot.Values;
        return new PlatformSettingsResponse(
            1,
            snapshot.Version.ToString(CultureInfo.InvariantCulture),
            snapshot.IsDefault,
            values.DisplayName,
            values.PrimaryLocale,
            values.TimeZone,
            new IngestionProposalPolicyContract(
                values.IngestionProposals.Enabled,
                values.IngestionProposals.MaximumSourceCount,
                values.IngestionProposals.MaximumSourceBytes,
                values.IngestionProposals.FailedRetryLimit),
            new BackupPolicyExpectationResponse(
                "operator-managed",
                values.BackupPolicyExpectation.ExpectedIntervalHours,
                values.BackupPolicyExpectation.ScheduleDescription,
                values.BackupPolicyExpectation.DailyRetentionCount,
                values.BackupPolicyExpectation.WeeklyRetentionCount,
                values.BackupPolicyExpectation.MonthlyRetentionCount,
                values.BackupPolicyExpectation.ProtectedBackupCount,
                values.BackupPolicyExpectation.RestoreVerificationMaxAgeDays),
            new InventoryFreshnessPolicyContract(values.InventoryFreshnessPolicy.WarningAfterHours),
            snapshot.UpdatedAt);
    }

    private static bool TryGetExpectedVersion(HttpContext context, out int version, out IResult? error)
    {
        var raw = context.Request.Headers.IfMatch.ToString();
        if (string.IsNullOrWhiteSpace(raw))
        {
            version = 0;
            error = Results.Problem(statusCode: StatusCodes.Status428PreconditionRequired,
                title: "If-Match-header vereist.", detail: "Lees eerst de actuele ETag en stuur die mee.");
            return false;
        }

        version = 0;
        var token = ETagHelper.FromHeaderValue(raw);
        if (token is null || !int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out version) || version < 0)
        {
            error = Results.Problem(statusCode: StatusCodes.Status400BadRequest,
                type: ProblemTypes.Validation, title: "Ongeldige If-Match-header.");
            return false;
        }

        error = null;
        return true;
    }

    private static Guid CurrentUserId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id) ? id : throw new InvalidOperationException("The authenticated user ID is missing.");
    }

    private static IResult NotFound() => Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);

    private static IResult ValidationProblem(string detail) => Results.Problem(
        statusCode: StatusCodes.Status422UnprocessableEntity,
        type: ProblemTypes.Validation,
        title: "Ongeldige instellingen.",
        detail: detail);

    private static IResult ConcurrencyProblem(string detail) => Results.Problem(
        statusCode: StatusCodes.Status412PreconditionFailed,
        type: ProblemTypes.ConcurrencyConflict,
        title: "Versieconflict.",
        detail: detail);
}

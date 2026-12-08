using System.Security.Claims;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Identity.UseCases;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Application.Knowledge.UseCases;
using ItWorx.KnowledgeHub.Contracts.Admin;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Contracts.Knowledge;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

public static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin")
            .WithTags("Admin")
            .RequireAuthorization(AuthorizationPolicies.RequireAdministrator);

        group.MapGet("/users", ListUsersAsync);

        group.MapPost("/users", CreateUserAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapPatch("/users/{userId:guid}", UpdateUserAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapPost("/users/{userId:guid}/recovery-tokens", IssueRecoveryTokenAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapPost("/trash/purge", PurgeTrashAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapGet("/staging-cleanup/status", GetStagingCleanupStatusAsync);

        group.MapPost("/staging-cleanup/run", RunStagingCleanupAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        return app;
    }

    private static async Task<Ok<StagingCleanupStatusResponse>> GetStagingCleanupStatusAsync(
        IPageCreationSessionRepository sessions,
        StagingCleanupStatusTracker statusTracker,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var activeCount = await sessions.CountOpenSessionsAsync(cancellationToken);
        var expiredCount = await sessions.CountExpiredOpenSessionsAsync(now, cancellationToken);
        var snapshot = statusTracker.GetSnapshot();

        return TypedResults.Ok(new StagingCleanupStatusResponse(
            activeCount, expiredCount, snapshot.RunInProgress, snapshot.LastRunStartedAt, snapshot.LastRunCompletedAt,
            snapshot.LastRunTrigger, ToSummary(snapshot.LastResult)));
    }

    private static async Task<Results<Ok<RunStagingCleanupResponse>, ProblemHttpResult>> RunStagingCleanupAsync(
        [FromBody] RunStagingCleanupRequest request,
        CleanupExpiredPageCreationSessionsUseCase useCase,
        StagingSessionCleanupOptions options,
        StagingCleanupStatusTracker statusTracker,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (request.DryRun)
        {
            var preview = await useCase.PreviewAsync(options.BatchSize, cancellationToken);
            return TypedResults.Ok(new RunStagingCleanupResponse(true, ToSummary(preview)!));
        }

        statusTracker.RecordStart(timeProvider.GetUtcNow(), "manual");
        var result = await useCase.ExecuteAsync(options.BatchSize, cancellationToken);
        statusTracker.RecordCompletion(timeProvider.GetUtcNow(), result);

        return TypedResults.Ok(new RunStagingCleanupResponse(false, ToSummary(result)!));
    }

    private static StagingCleanupRunSummary? ToSummary(StagingCleanupRunResult? result) => result is null
        ? null
        : new StagingCleanupRunSummary(
            result.SessionsExpired, result.SessionsClaimed, result.SessionsLostRace,
            result.AttachmentReferencesRemoved, result.BlobsRemoved, result.Errors);

    private static async Task<Results<Ok<TrashPurgeResponse>, ProblemHttpResult>> PurgeTrashAsync(
        IWorkspaceRepository workspaces,
        PurgeTrashUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await useCase.ExecuteAsync(
            new PurgeTrashCommand(workspaceId.Value, CurrentUserId(principal), correlationId), cancellationToken);

        return TypedResults.Ok(new TrashPurgeResponse(result.PurgedCount));
    }

    private static async Task<Ok<IReadOnlyList<UserSummaryResponse>>> ListUsersAsync(
        ListWorkspaceUsersUseCase useCase,
        CancellationToken cancellationToken)
    {
        var users = await useCase.ExecuteAsync(cancellationToken);
        IReadOnlyList<UserSummaryResponse> response = users
            .Select(user => new UserSummaryResponse(
                user.Account.Id,
                user.Account.DisplayName,
                user.Account.Email,
                user.Role.ToString(),
                user.Account.Enabled,
                user.Account.CreatedAt,
                user.Account.LastLoginAt))
            .ToList();

        return TypedResults.Ok(response);
    }

    private static async Task<Results<Ok<UserSummaryResponse>, ProblemHttpResult>> CreateUserAsync(
        [FromBody] CreateUserRequest request,
        CreateWorkspaceUserUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var actorId = CurrentUserId(principal);

        var result = await useCase.ExecuteAsync(
            request.DisplayName,
            request.Email,
            request.Password,
            request.Role,
            actorId,
            correlationId,
            cancellationToken);

        if (result.Status == CreateWorkspaceUserStatus.Success)
        {
            return TypedResults.Ok(new UserSummaryResponse(
                result.Account!.Id,
                result.Account.DisplayName,
                result.Account.Email,
                result.Role!.Value.ToString(),
                result.Account.Enabled,
                result.Account.CreatedAt,
                result.Account.LastLoginAt));
        }

        return TypedResults.Problem(
            statusCode: StatusCodes.Status422UnprocessableEntity,
            type: ProblemTypes.Validation,
            title: "Kan gebruiker niet aanmaken.",
            detail: string.Join(" ", result.Errors));
    }

    private static async Task<Results<Ok, ProblemHttpResult>> UpdateUserAsync(
        Guid userId,
        [FromBody] UpdateUserRequest request,
        UpdateWorkspaceUserUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var actorId = CurrentUserId(principal);

        var result = await useCase.ExecuteAsync(
            userId,
            request.Role,
            request.Enabled,
            actorId,
            correlationId,
            cancellationToken);

        return result.Status switch
        {
            UpdateWorkspaceUserStatus.Success => TypedResults.Ok(),

            UpdateWorkspaceUserStatus.UserNotFound => TypedResults.Problem(
                statusCode: StatusCodes.Status404NotFound,
                type: ProblemTypes.NotFound,
                title: "Gebruiker niet gevonden."),

            UpdateWorkspaceUserStatus.WouldRemoveLastAdministrator => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                type: ProblemTypes.LastAdministrator,
                title: "Kan laatste beheerder niet wijzigen.",
                detail: "Er moet minstens één ingeschakelde beheerder overblijven."),

            _ => TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: ProblemTypes.Validation,
                title: "Ongeldige aanvraag.",
                detail: string.Join(" ", result.Errors))
        };
    }

    private static async Task<Results<Ok<IssueRecoveryTokenResponse>, ProblemHttpResult>> IssueRecoveryTokenAsync(
        Guid userId,
        IssueRecoveryTokenUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var actorId = CurrentUserId(principal);

        var result = await useCase.ExecuteAsync(userId, actorId, correlationId, cancellationToken);

        if (result.Status == IssueRecoveryTokenStatus.UserNotFound)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status404NotFound,
                type: ProblemTypes.NotFound,
                title: "Gebruiker niet gevonden.");
        }

        return TypedResults.Ok(new IssueRecoveryTokenResponse(result.RawToken!, result.ExpiresAt!.Value));
    }

    private static Guid CurrentUserId(ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
}

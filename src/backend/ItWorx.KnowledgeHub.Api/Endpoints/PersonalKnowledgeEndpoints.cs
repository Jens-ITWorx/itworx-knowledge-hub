using System.Globalization;
using System.Security.Claims;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Knowledge;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.PersonalKnowledge;
using ItWorx.KnowledgeHub.Application.PersonalKnowledge.UseCases;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Contracts.PersonalKnowledge;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

/// <summary>
/// Personal, server-side favourites and recent visits (M10-A05). Only an interactive
/// workspace member (Reader or higher, cookie session) can use these routes; the
/// signed-in user and default workspace are always derived server-side, never taken
/// from the request. None of these actions changes page content, tags or revisions.
/// </summary>
public static class PersonalKnowledgeEndpoints
{
    public static IEndpointRouteBuilder MapPersonalKnowledgeEndpoints(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/v1/me")
            .WithTags("Personal navigation")
            .RequireAuthorization(AuthorizationPolicies.RequireReader);

        me.MapGet("/favorites", GetFavoritesAsync);
        me.MapPut("/favorites/{pageId:guid}", AddFavoriteAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .RequireRateLimiting(RateLimitPolicies.PersonalNavigation);
        me.MapDelete("/favorites/{pageId:guid}", RemoveFavoriteAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .RequireRateLimiting(RateLimitPolicies.PersonalNavigation);

        me.MapGet("/recent-pages", GetRecentPagesAsync);
        me.MapPost("/recent-pages/{pageId:guid}", RecordVisitAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .RequireRateLimiting(RateLimitPolicies.PersonalNavigation);

        return app;
    }

    private static async Task<IResult> GetFavoritesAsync(
        IWorkspaceRepository workspaces,
        GetFavoritesUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return NotFound();
        }

        var snapshot = await useCase.ExecuteAsync(workspaceId.Value, CurrentUserId(principal), cancellationToken);
        return FavoritesResult(context, snapshot);
    }

    private static Task<IResult> AddFavoriteAsync(
        Guid pageId,
        IWorkspaceRepository workspaces,
        AddFavoriteUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext context,
        CancellationToken cancellationToken) =>
        ChangeFavoriteAsync(pageId, workspaces, principal, context, useCase.ExecuteAsync, cancellationToken);

    private static Task<IResult> RemoveFavoriteAsync(
        Guid pageId,
        IWorkspaceRepository workspaces,
        RemoveFavoriteUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext context,
        CancellationToken cancellationToken) =>
        ChangeFavoriteAsync(pageId, workspaces, principal, context, useCase.ExecuteAsync, cancellationToken);

    private static async Task<IResult> ChangeFavoriteAsync(
        Guid pageId,
        IWorkspaceRepository workspaces,
        ClaimsPrincipal principal,
        HttpContext context,
        Func<ChangeFavoriteCommand, CancellationToken, Task<FavoriteChangeResult>> execute,
        CancellationToken cancellationToken)
    {
        if (!TryGetExpectedVersion(context, out var expectedVersion, out var preconditionError))
        {
            return preconditionError!;
        }

        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return NotFound();
        }

        var result = await execute(
            new ChangeFavoriteCommand(workspaceId.Value, CurrentUserId(principal), pageId, expectedVersion),
            cancellationToken);

        return result.Status switch
        {
            FavoriteChangeStatus.Success => FavoritesResult(context, result.Snapshot!),
            FavoriteChangeStatus.PageNotFound => NotFound(),
            FavoriteChangeStatus.PreconditionFailed => Results.Problem(
                statusCode: StatusCodes.Status412PreconditionFailed,
                type: ProblemTypes.ConcurrencyConflict,
                title: "Versieconflict.",
                detail: "Je favorieten zijn intussen gewijzigd. Laad ze opnieuw en probeer het nog eens."),
            FavoriteChangeStatus.LimitReached => Results.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: ProblemTypes.Validation,
                title: "Te veel favorieten.",
                detail: string.Create(
                    CultureInfo.InvariantCulture,
                    $"Je kunt maximaal {Domain.PersonalKnowledge.PersonalFavorites.MaximumItems} favorieten bewaren.")),
            _ => throw new InvalidOperationException($"Unexpected favourite status {result.Status}.")
        };
    }

    private static async Task<IResult> GetRecentPagesAsync(
        int? limit,
        IWorkspaceRepository workspaces,
        GetRecentPagesUseCase useCase,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var effectiveLimit = limit ?? GetRecentPagesUseCase.DefaultLimit;
        if (!GetRecentPagesUseCase.IsValidLimit(effectiveLimit))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                type: ProblemTypes.Validation,
                title: "Ongeldige limiet.",
                detail: "De limiet moet tussen 1 en 50 liggen.");
        }

        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return NotFound();
        }

        var items = await useCase.ExecuteAsync(workspaceId.Value, CurrentUserId(principal), effectiveLimit, cancellationToken);
        return Results.Ok(new RecentPagesResponse(items.Select(ToItem).ToList()));
    }

    private static async Task<IResult> RecordVisitAsync(
        Guid pageId,
        IWorkspaceRepository workspaces,
        RecordPageVisitUseCase useCase,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return NotFound();
        }

        var status = await useCase.ExecuteAsync(workspaceId.Value, CurrentUserId(principal), pageId, cancellationToken);
        return status == RecordVisitStatus.Recorded ? Results.NoContent() : NotFound();
    }

    private static IResult FavoritesResult(HttpContext context, FavoritesSnapshot snapshot)
    {
        var etag = snapshot.Version.ToString(CultureInfo.InvariantCulture);
        context.Response.Headers.ETag = ETagHelper.ToHeaderValue(etag);
        return Results.Ok(new FavoritesResponse(etag, snapshot.Items.Select(ToItem).ToList()));
    }

    private static PersonalPageItem ToItem(PersonalPageEntry entry) =>
        new(entry.PageId, entry.ParentPageId, entry.Title, entry.Slug, entry.DocumentType.ToString(), entry.At);

    private static bool TryGetExpectedVersion(HttpContext context, out int version, out IResult? error)
    {
        version = 0;
        var raw = context.Request.Headers.IfMatch.ToString();
        if (string.IsNullOrWhiteSpace(raw))
        {
            error = Results.Problem(
                statusCode: StatusCodes.Status428PreconditionRequired,
                title: "If-Match-header vereist.",
                detail: "Lees eerst de actuele ETag van je favorieten en stuur die mee.");
            return false;
        }

        var token = ETagHelper.FromHeaderValue(raw);
        if (token is null || !int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out version))
        {
            error = Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                type: ProblemTypes.Validation,
                title: "Ongeldige If-Match-header.");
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

    private static IResult NotFound() =>
        Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
}

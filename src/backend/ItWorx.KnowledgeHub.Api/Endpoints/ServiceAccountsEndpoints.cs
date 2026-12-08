using System.Security.Claims;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Automation.UseCases;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Contracts.Automation;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Domain.Automation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

/// <summary>
/// Administrative, cookie-authenticated-only endpoints for creating, listing,
/// rotating and revoking service accounts/tokens (docs/09-api-contract.md "Service
/// accounts": "Administrative browser/API endpoints create, list, rotate and revoke
/// accounts/tokens."). Deliberately not reachable by a service token itself — a
/// service account can never mint or escalate its own credentials.
/// </summary>
public static class ServiceAccountsEndpoints
{
    public static IEndpointRouteBuilder MapServiceAccountsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/service-accounts")
            .WithTags("Service accounts")
            .RequireAuthorization(AuthorizationPolicies.RequireAdministrator);

        group.MapGet("", ListAsync);

        group.MapPost("", CreateAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapPost("/{serviceAccountId:guid}/tokens", IssueTokenAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapPost("/tokens/{tokenId:guid}/revoke", RevokeTokenAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        return app;
    }

    private static async Task<Ok<ServiceAccountListResponse>> ListAsync(
        IWorkspaceRepository workspaces, ListServiceAccountsUseCase useCase, CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Ok(new ServiceAccountListResponse([]));
        }

        var accounts = await useCase.ExecuteAsync(workspaceId.Value, cancellationToken);
        return TypedResults.Ok(new ServiceAccountListResponse(accounts.Select(ToSummary).ToList()));
    }

    private static async Task<Results<Ok<CreatedServiceAccountToken>, ProblemHttpResult>> CreateAsync(
        [FromBody] CreateServiceAccountRequest request,
        IWorkspaceRepository workspaces,
        CreateServiceAccountUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        var invalidScopes = request.Scopes.Where(scope => !Scopes.IsValid(scope)).ToList();
        if (invalidScopes.Count > 0)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation,
                detail: $"Onbekende scope(s): {string.Join(", ", invalidScopes)}.");
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await useCase.ExecuteAsync(
            new CreateServiceAccountCommand(workspaceId.Value, request.Name, request.Description, request.Scopes, CurrentUserId(principal), correlationId),
            cancellationToken);

        return TypedResults.Ok(new CreatedServiceAccountToken(result.ServiceAccountId, result.TokenId, result.RawToken));
    }

    private static async Task<Results<Ok<CreatedServiceAccountToken>, ProblemHttpResult>> IssueTokenAsync(
        Guid serviceAccountId,
        [FromBody] IssueServiceAccountTokenRequest request,
        IssueServiceAccountTokenUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var invalidScopes = request.Scopes.Where(scope => !Scopes.IsValid(scope)).ToList();
        if (invalidScopes.Count > 0)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation,
                detail: $"Onbekende scope(s): {string.Join(", ", invalidScopes)}.");
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await useCase.ExecuteAsync(
            new IssueServiceAccountTokenCommand(serviceAccountId, request.Scopes, CurrentUserId(principal), correlationId),
            cancellationToken);

        if (result.TokenId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.ServiceAccountNotFound);
        }

        return TypedResults.Ok(new CreatedServiceAccountToken(serviceAccountId, result.TokenId.Value, result.RawToken!));
    }

    private static async Task<Results<Ok, ProblemHttpResult>> RevokeTokenAsync(
        Guid tokenId, RevokeServiceAccountTokenUseCase useCase, ClaimsPrincipal principal, HttpContext httpContext, CancellationToken cancellationToken)
    {
        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var revoked = await useCase.ExecuteAsync(new RevokeServiceAccountTokenCommand(tokenId, CurrentUserId(principal), correlationId), cancellationToken);

        return revoked
            ? TypedResults.Ok()
            : TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.ServiceAccountTokenNotFound);
    }

    private static ServiceAccountSummary ToSummary(ServiceAccountView view) =>
        new(
            view.Account.Id, view.Account.Name, view.Account.Description, view.Account.Enabled, view.Account.CreatedAt,
            view.Tokens.Select(token => new ServiceAccountTokenSummary(
                token.Id, token.PublicId, token.Scopes, token.CreatedAt, token.LastUsedAt, token.ExpiresAt, token.RevokedAt))
                .ToList());

    private static Guid CurrentUserId(ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
}

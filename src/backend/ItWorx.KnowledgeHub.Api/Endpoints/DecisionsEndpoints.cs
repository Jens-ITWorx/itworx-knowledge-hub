using System.Security.Claims;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Knowledge;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Decisions.UseCases;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Contracts.Decisions;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

public static class DecisionsEndpoints
{
    public static IEndpointRouteBuilder MapDecisionsEndpoints(this IEndpointRouteBuilder app)
    {
        // See PagesEndpoints.cs's identical comment (ADR-015).
        var group = app.MapGroup("/api/v1/decisions").WithTags("Decisions");

        group.MapGet("", ListAsync).RequireContentAccess(WorkspaceRole.Reader, Scopes.DecisionsRead);
        group.MapGet("/{decisionId:guid}", GetAsync).RequireContentAccess(WorkspaceRole.Reader, Scopes.DecisionsRead);

        group.MapPost("", CreateAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.DecisionsWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .AddEndpointFilter<IdempotencyEndpointFilter>();

        group.MapPost("/{decisionId:guid}/accept", AcceptAsync)
            .RequireAuthorization(AuthorizationPolicies.RequireEditor)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapPost("/{decisionId:guid}/reject", RejectAsync)
            .RequireAuthorization(AuthorizationPolicies.RequireEditor)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapPost("/{decisionId:guid}/withdraw", WithdrawAsync)
            .RequireAuthorization(AuthorizationPolicies.RequireEditor)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        return app;
    }

    private static async Task<Ok<DecisionListResponse>> ListAsync(
        IWorkspaceRepository workspaces,
        IPageRepository pages,
        ListDecisionsUseCase useCase,
        [FromQuery] Guid? projectId,
        [FromQuery] string? status,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Ok(new DecisionListResponse([], null));
        }

        var result = await useCase.ExecuteAsync(workspaceId.Value, projectId, status, cursor, limit ?? 50, cancellationToken);

        var items = new List<DecisionSummary>(result.Items.Count);
        foreach (var decision in result.Items)
        {
            var page = await pages.FindAsync(decision.PageId, cancellationToken);
            items.Add(new DecisionSummary(
                decision.Id, decision.ProjectId, decision.DecisionNumber, decision.Status.ToString(),
                page?.TitleValue ?? string.Empty,
                decision.DecisionDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                decision.Summary, decision.UpdatedAt));
        }

        return TypedResults.Ok(new DecisionListResponse(items, result.NextCursor));
    }

    private static async Task<Results<Ok<DecisionDetail>, ProblemHttpResult>> GetAsync(
        Guid decisionId, GetDecisionUseCase useCase, HttpContext httpContext, CancellationToken cancellationToken)
    {
        var result = await useCase.ExecuteAsync(decisionId, cancellationToken);
        if (result is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.DecisionNotFound);
        }

        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(result.ETag);
        return TypedResults.Ok(ToDecisionDetail(result));
    }

    private static async Task<Results<Ok<DecisionDetail>, ProblemHttpResult>> CreateAsync(
        [FromBody] CreateDecisionRequest request,
        IWorkspaceRepository workspaces,
        CreateDecisionUseCase createUseCase,
        GetDecisionUseCase getUseCase,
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
        var result = await createUseCase.ExecuteAsync(
            new CreateDecisionCommand(
                workspaceId.Value, request.ParentPageId, request.ProjectId, request.Title, request.Markdown,
                request.Summary, request.SupersedesDecisionId, CurrentUserId(principal), correlationId),
            cancellationToken);

        if (result.Status != OperationStatus.Success)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation, detail: string.Join(" ", result.Errors));
        }

        var detail = await getUseCase.ExecuteAsync(result.Value, cancellationToken);
        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(detail!.ETag);
        return TypedResults.Ok(ToDecisionDetail(detail));
    }

    private static async Task<Results<Ok<DecisionDetail>, ProblemHttpResult>> AcceptAsync(
        Guid decisionId, AcceptDecisionUseCase useCase, GetDecisionUseCase getUseCase, HttpContext httpContext, CancellationToken cancellationToken) =>
        await ApplyTransitionAsync(
            decisionId, httpContext,
            (etag, actorId, correlationId) => useCase.ExecuteAsync(new AcceptDecisionCommand(decisionId, etag, actorId, correlationId), cancellationToken),
            getUseCase, cancellationToken);

    private static async Task<Results<Ok<DecisionDetail>, ProblemHttpResult>> RejectAsync(
        Guid decisionId, RejectDecisionUseCase useCase, GetDecisionUseCase getUseCase, HttpContext httpContext, CancellationToken cancellationToken) =>
        await ApplyTransitionAsync(
            decisionId, httpContext,
            (etag, actorId, correlationId) => useCase.ExecuteAsync(new RejectDecisionCommand(decisionId, etag, actorId, correlationId), cancellationToken),
            getUseCase, cancellationToken);

    private static async Task<Results<Ok<DecisionDetail>, ProblemHttpResult>> WithdrawAsync(
        Guid decisionId, WithdrawDecisionUseCase useCase, GetDecisionUseCase getUseCase, HttpContext httpContext, CancellationToken cancellationToken) =>
        await ApplyTransitionAsync(
            decisionId, httpContext,
            (etag, actorId, correlationId) => useCase.ExecuteAsync(new WithdrawDecisionCommand(decisionId, etag, actorId, correlationId), cancellationToken),
            getUseCase, cancellationToken);

    private static async Task<Results<Ok<DecisionDetail>, ProblemHttpResult>> ApplyTransitionAsync(
        Guid decisionId,
        HttpContext httpContext,
        Func<string, Guid, string?, Task<OperationResult>> transition,
        GetDecisionUseCase getUseCase,
        CancellationToken cancellationToken)
    {
        var ifMatch = ETagHelper.FromHeaderValue(httpContext.Request.Headers.IfMatch);
        if (ifMatch is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status428PreconditionRequired, type: ProblemTypes.Validation);
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await transition(ifMatch, CurrentUserId(httpContext.User), correlationId);

        if (result.Status != OperationStatus.Success)
        {
            return result.Status switch
            {
                OperationStatus.NotFound => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.DecisionNotFound),
                OperationStatus.ConcurrencyConflict => TypedResults.Problem(
                    statusCode: StatusCodes.Status412PreconditionFailed, type: ProblemTypes.ConcurrencyConflict, title: "Versieconflict."),
                OperationStatus.InvalidTransition => TypedResults.Problem(
                    statusCode: StatusCodes.Status409Conflict, type: ProblemTypes.DecisionInvalidTransition,
                    title: "Ongeldige statusovergang.", detail: string.Join(" ", result.Errors)),
                _ => TypedResults.Problem(
                    statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation, detail: string.Join(" ", result.Errors))
            };
        }

        var detail = await getUseCase.ExecuteAsync(decisionId, cancellationToken);
        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(detail!.ETag);
        return TypedResults.Ok(ToDecisionDetail(detail));
    }

    private static DecisionDetail ToDecisionDetail(DecisionDetailResult result) =>
        new(
            result.Decision.Id, result.Decision.WorkspaceId, result.Decision.ProjectId, result.Decision.PageId,
            result.Decision.DecisionNumber, result.Decision.Status.ToString(),
            result.Decision.DecisionDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            result.Page.Page.TitleValue, result.Page.Page.Markdown, result.Page.RenderedHtml, result.Decision.Summary,
            result.Supersedes is null ? null : new DecisionLineageEntry(
                result.Supersedes.Id, result.Supersedes.DecisionNumber, result.Supersedes.Status.ToString(), result.Supersedes.Summary),
            result.SupersededBy is null ? null : new DecisionLineageEntry(
                result.SupersededBy.Id, result.SupersededBy.DecisionNumber, result.SupersededBy.Status.ToString(), result.SupersededBy.Summary),
            result.Decision.CreatedAt, result.Decision.UpdatedAt, result.ETag);

    private static Guid CurrentUserId(ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
}

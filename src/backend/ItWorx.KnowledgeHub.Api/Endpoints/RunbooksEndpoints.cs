using System.Security.Claims;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Knowledge;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Runbooks.UseCases;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Contracts.Runbooks;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

public static class RunbooksEndpoints
{
    public static IEndpointRouteBuilder MapRunbooksEndpoints(this IEndpointRouteBuilder app)
    {
        // See PagesEndpoints.cs's identical comment (ADR-015).
        var group = app.MapGroup("/api/v1/runbooks").WithTags("Runbooks");

        group.MapGet("", ListAsync).RequireContentAccess(WorkspaceRole.Reader, Scopes.RunbooksRead);
        group.MapGet("/{runbookId:guid}", GetAsync).RequireContentAccess(WorkspaceRole.Reader, Scopes.RunbooksRead);

        group.MapPost("", CreateAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.RunbooksWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .AddEndpointFilter<IdempotencyEndpointFilter>();

        group.MapPost("/{runbookId:guid}/validate", ValidateAsync)
            .RequireAuthorization(AuthorizationPolicies.RequireEditor)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapPut("/{runbookId:guid}/profile", UpdateProfileAsync)
            .RequireAuthorization(AuthorizationPolicies.RequireEditor)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        return app;
    }

    private static async Task<Ok<RunbookListResponse>> ListAsync(
        IWorkspaceRepository workspaces,
        ListRunbooksUseCase useCase,
        GetRunbookUseCase getUseCase,
        [FromQuery] string? riskLevel,
        [FromQuery] string? status,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Ok(new RunbookListResponse([], null));
        }

        var result = await useCase.ExecuteAsync(workspaceId.Value, riskLevel, status, cursor, limit ?? 50, cancellationToken);

        var items = new List<RunbookSummary>(result.Items.Count);
        foreach (var runbook in result.Items)
        {
            var detail = await getUseCase.ExecuteAsync(runbook.Id, cancellationToken);
            if (detail is not null)
            {
                items.Add(new RunbookSummary(
                    runbook.Id, runbook.PageId, detail.Page.Page.TitleValue, runbook.RiskLevel.ToString(),
                    runbook.Status.ToString(), detail.IsStale, runbook.LastValidatedAt, runbook.UpdatedAt));
            }
        }

        return TypedResults.Ok(new RunbookListResponse(items, result.NextCursor));
    }

    private static async Task<Results<Ok<RunbookDetail>, ProblemHttpResult>> GetAsync(
        Guid runbookId, GetRunbookUseCase useCase, HttpContext httpContext, CancellationToken cancellationToken)
    {
        var result = await useCase.ExecuteAsync(runbookId, cancellationToken);
        if (result is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.RunbookNotFound);
        }

        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(result.ETag);
        return TypedResults.Ok(ToRunbookDetail(result));
    }

    private static async Task<Results<Ok<RunbookDetail>, ProblemHttpResult>> CreateAsync(
        [FromBody] CreateRunbookRequest request,
        IWorkspaceRepository workspaces,
        CreateRunbookUseCase createUseCase,
        GetRunbookUseCase getUseCase,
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
            new CreateRunbookCommand(
                workspaceId.Value, request.ParentPageId, request.Title, request.Markdown, request.TemplateKey,
                request.RiskLevel, request.RequiresMaintenanceWindow, request.EstimatedDurationMinutes,
                CurrentUserId(principal), correlationId),
            cancellationToken);

        if (result.Status != OperationStatus.Success)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation, detail: string.Join(" ", result.Errors));
        }

        var detail = await getUseCase.ExecuteAsync(result.Value, cancellationToken);
        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(detail!.ETag);
        return TypedResults.Ok(ToRunbookDetail(detail));
    }

    private static async Task<Results<Ok<RunbookDetail>, ProblemHttpResult>> ValidateAsync(
        Guid runbookId,
        ValidateRunbookUseCase useCase,
        GetRunbookUseCase getUseCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var ifMatch = ETagHelper.FromHeaderValue(httpContext.Request.Headers.IfMatch);
        if (ifMatch is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status428PreconditionRequired, type: ProblemTypes.Validation);
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await useCase.ExecuteAsync(
            new ValidateRunbookCommand(runbookId, ifMatch, CurrentUserId(principal), correlationId), cancellationToken);

        if (result.Status != OperationStatus.Success)
        {
            return ToProblem(result.Status, result.Errors);
        }

        var detail = await getUseCase.ExecuteAsync(runbookId, cancellationToken);
        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(detail!.ETag);
        return TypedResults.Ok(ToRunbookDetail(detail));
    }

    private static async Task<Results<Ok<RunbookDetail>, ProblemHttpResult>> UpdateProfileAsync(
        Guid runbookId,
        [FromBody] UpdateRunbookProfileRequest request,
        UpdateRunbookProfileUseCase useCase,
        GetRunbookUseCase getUseCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var ifMatch = ETagHelper.FromHeaderValue(httpContext.Request.Headers.IfMatch);
        if (ifMatch is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status428PreconditionRequired, type: ProblemTypes.Validation);
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await useCase.ExecuteAsync(
            new UpdateRunbookProfileCommand(
                runbookId, request.Owner, request.RiskLevel, request.Status, request.RequiresMaintenanceWindow,
                request.EstimatedDurationMinutes, request.ReviewDueAt, ifMatch, CurrentUserId(principal), correlationId),
            cancellationToken);

        if (result.Status != OperationStatus.Success)
        {
            return ToProblem(result.Status, result.Errors);
        }

        var detail = await getUseCase.ExecuteAsync(runbookId, cancellationToken);
        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(detail!.ETag);
        return TypedResults.Ok(ToRunbookDetail(detail));
    }

    private static ProblemHttpResult ToProblem(OperationStatus status, IReadOnlyList<string> errors) =>
        status switch
        {
            OperationStatus.NotFound => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.RunbookNotFound),
            OperationStatus.ConcurrencyConflict => TypedResults.Problem(
                statusCode: StatusCodes.Status412PreconditionFailed, type: ProblemTypes.ConcurrencyConflict, title: "Versieconflict."),
            _ => TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation, detail: string.Join(" ", errors))
        };

    private static RunbookDetail ToRunbookDetail(RunbookDetailResult result) =>
        new(
            result.Runbook.Id, result.Runbook.PageId, result.Runbook.Owner, result.Runbook.RiskLevel.ToString(),
            result.Runbook.Status.ToString(), result.Runbook.RequiresMaintenanceWindow, result.Runbook.EstimatedDurationMinutes,
            result.Runbook.ReviewDueAt?.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            result.Runbook.LastValidatedAt, result.Runbook.ValidatedBy, result.IsStale,
            result.Page.Page.TitleValue, result.Page.Page.Markdown, result.Page.RenderedHtml, result.Page.Page.CurrentRevisionNumber,
            result.Runbook.CreatedAt, result.Runbook.UpdatedAt, result.ETag);

    private static Guid CurrentUserId(ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
}

using System.Security.Claims;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Knowledge.UseCases;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Contracts.Knowledge;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

/// <summary>Draft autosave — private per user, never silently overwrites a newer
/// published revision (docs/27-acceptance-matrix.md, M2-A04).</summary>
public static class DraftsEndpoints
{
    public static IEndpointRouteBuilder MapDraftsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/drafts")
            .WithTags("Drafts")
            .RequireAuthorization(AuthorizationPolicies.RequireEditor);

        group.MapGet("/{draftKey}", GetDraftAsync);

        group.MapPut("/{draftKey}", SaveDraftAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapDelete("/{draftKey}", DiscardDraftAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        return app;
    }

    private static async Task<Results<Ok<DraftResponse>, ProblemHttpResult>> GetDraftAsync(
        string draftKey,
        IWorkspaceRepository workspaces,
        GetDraftUseCase useCase,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        var draft = await useCase.ExecuteAsync(workspaceId.Value, CurrentUserId(principal), draftKey, cancellationToken);
        if (draft is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        return TypedResults.Ok(new DraftResponse(
            draft.DraftKey, draft.PageId, draft.BaseRevisionNumber, draft.Title, draft.Markdown, draft.UpdatedAt, draft.ExpiresAt,
            BaseRevisionIsStale: false, draft.Tags, draft.DocumentType, draft.DocumentStatus, draft.ChangeSummary));
    }

    private static async Task<Ok<DraftResponse>> SaveDraftAsync(
        string draftKey,
        [FromBody] SaveDraftRequest request,
        IWorkspaceRepository workspaces,
        SaveDraftUseCase useCase,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var workspaceId = (await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken))!.Value;
        var result = await useCase.ExecuteAsync(
            new SaveDraftCommand(
                workspaceId,
                CurrentUserId(principal),
                draftKey,
                request.PageId,
                request.BaseRevisionNumber,
                request.Title,
                request.Markdown,
                request.Tags,
                request.DocumentType,
                request.DocumentStatus,
                request.ChangeSummary),
            cancellationToken);

        var draft = result.Draft;
        return TypedResults.Ok(new DraftResponse(
            draft.DraftKey,
            draft.PageId,
            draft.BaseRevisionNumber,
            draft.Title,
            draft.Markdown,
            draft.UpdatedAt,
            draft.ExpiresAt,
            result.BaseRevisionIsStale,
            draft.Tags,
            draft.DocumentType,
            draft.DocumentStatus,
            draft.ChangeSummary));
    }

    private static async Task<Results<Ok, ProblemHttpResult>> DiscardDraftAsync(
        string draftKey,
        IWorkspaceRepository workspaces,
        DiscardDraftUseCase useCase,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        var removed = await useCase.ExecuteAsync(workspaceId.Value, CurrentUserId(principal), draftKey, cancellationToken);
        return removed
            ? TypedResults.Ok()
            : TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
    }

    private static Guid CurrentUserId(ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
}

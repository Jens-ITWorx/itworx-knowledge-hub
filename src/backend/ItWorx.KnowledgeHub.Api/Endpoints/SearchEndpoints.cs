using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Knowledge.UseCases;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Contracts.Knowledge;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

public static class SearchEndpoints
{
    public static IEndpointRouteBuilder MapSearchEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/search", SearchAsync)
            .WithTags("Search")
            .RequireRateLimiting(RateLimitPolicies.Search)
            .RequireContentAccess(WorkspaceRole.Reader, Scopes.KnowledgeSearch);

        return app;
    }

    private static async Task<Results<Ok<SearchResponse>, ProblemHttpResult>> SearchAsync(
        [FromQuery] string? q,
        [FromQuery] string? tag,
        [FromQuery] string? type,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        IWorkspaceRepository workspaces,
        SearchPagesUseCase useCase,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        var result = await useCase.ExecuteAsync(
            new SearchPagesQuery(workspaceId.Value, q ?? string.Empty, tag, type, cursor, limit ?? 25),
            cancellationToken);

        IReadOnlyList<SearchResultItem> items = result.Items
            .Select(hit => new SearchResultItem(
                hit.Id, hit.ParentPageId, hit.Title, hit.Slug, hit.DocumentType, hit.DocumentStatus, hit.Tags, hit.UpdatedAt, hit.Snippet))
            .ToList();

        return TypedResults.Ok(new SearchResponse(items, result.NextCursor));
    }
}

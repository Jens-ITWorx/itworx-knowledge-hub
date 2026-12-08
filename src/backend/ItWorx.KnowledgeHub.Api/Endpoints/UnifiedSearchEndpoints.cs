using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.UnifiedSearch;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Contracts.UnifiedSearch;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

public static class UnifiedSearchEndpoints
{
    public static IEndpointRouteBuilder MapUnifiedSearchEndpoints(this IEndpointRouteBuilder app)
    {
        // Unified search includes projects and infrastructure services. Keep it on
        // the human workspace-reader policy so a bearer token with only
        // knowledge:search cannot gain either resource's scope through aggregation.
        app.MapGet("/api/v1/unified-search", SearchAsync)
            .WithTags("Search")
            .RequireRateLimiting(RateLimitPolicies.Search)
            .RequireAuthorization(AuthorizationPolicies.RequireReader);

        return app;
    }

    private static async Task<Results<Ok<UnifiedSearchResponse>, ProblemHttpResult>> SearchAsync(
        [FromQuery] string? q,
        [FromQuery] string? tag,
        [FromQuery] string? kind,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        IWorkspaceRepository workspaces,
        UnifiedSearchUseCase useCase,
        CancellationToken cancellationToken)
    {
        if (!TryParseKind(kind, out var searchKind))
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: ProblemTypes.Validation,
                detail: "Kind must be one of: knowledge, projects, services, runbooks, decisions.");
        }

        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        var result = await useCase.ExecuteAsync(workspaceId.Value, q, tag, searchKind, cursor, limit ?? 25, cancellationToken);
        IReadOnlyList<UnifiedSearchResultItem> items = result.Items
            .Select(hit => new UnifiedSearchResultItem(
                ToPublicKind(hit.Kind), hit.Id, hit.Title, hit.Summary, hit.Snippet, hit.UpdatedAt, hit.Href,
                hit.Path, hit.PathTruncated))
            .ToArray();
        var counts = new UnifiedSearchCounts(
            result.Counts.Knowledge, result.Counts.Projects, result.Counts.Services,
            result.Counts.Runbooks, result.Counts.Decisions);

        return TypedResults.Ok(new UnifiedSearchResponse(items, counts, result.NextCursor));
    }

    private static bool TryParseKind(string? value, out UnifiedSearchKind? kind)
    {
        kind = null;
        if (value is null)
        {
            return true;
        }

        kind = value.Trim().ToLowerInvariant() switch
        {
            "knowledge" => UnifiedSearchKind.Knowledge,
            "projects" => UnifiedSearchKind.Projects,
            "services" => UnifiedSearchKind.Services,
            "runbooks" => UnifiedSearchKind.Runbooks,
            "decisions" => UnifiedSearchKind.Decisions,
            _ => null
        };
        return kind is not null;
    }

    private static string ToPublicKind(string kind) => kind switch
    {
        "knowledge" => "knowledge",
        "project" => "projects",
        "service" => "services",
        "runbook" => "runbooks",
        "decision" => "decisions",
        _ => throw new InvalidOperationException($"Unexpected unified search kind '{kind}'.")
    };
}

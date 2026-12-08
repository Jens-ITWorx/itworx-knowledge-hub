using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Application.Identity.UseCases;
using ItWorx.KnowledgeHub.Contracts.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

/// <summary>Interactive-only, workspace-scoped support endpoints for the web UI (not
/// reachable by a service-account token — no automation use case has been named for
/// these yet, and keeping them cookie-only is the narrower default per
/// docs/adr/ADR-029-v2-r5-final-hardening.md).</summary>
public static class WorkspaceEndpoints
{
    public static IEndpointRouteBuilder MapWorkspaceEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/workspace/members", SearchMembersAsync)
            .WithTags("Workspace")
            .RequireAuthorization(AuthorizationPolicies.RequireReader);

        return app;
    }

    private static async Task<Ok<WorkspaceMemberListResponse>> SearchMembersAsync(
        SearchWorkspaceMembersUseCase useCase,
        [FromQuery] string? q,
        CancellationToken cancellationToken)
    {
        var results = await useCase.ExecuteAsync(q, cancellationToken);
        return TypedResults.Ok(new WorkspaceMemberListResponse(
            results.Select(result => new WorkspaceMemberSummary(result.Id, result.DisplayName, result.Email)).ToArray()));
    }
}

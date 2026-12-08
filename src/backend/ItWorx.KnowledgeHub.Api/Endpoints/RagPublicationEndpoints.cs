using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Knowledge.UseCases;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Contracts.Knowledge;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

/// <summary>
/// A single, deliberately narrow read-only endpoint for RAGcore's n8n sync
/// (docs/32-rag-publication-convention.md) — reuses the existing Reader/
/// <c>pages:read</c> content-access policy, no new scope. Not a general
/// <c>GET /pages</c> enumeration: only pages explicitly opted in via the
/// <c>rag:publish</c> tag are ever returned.
/// </summary>
public static class RagPublicationEndpoints
{
    public static IEndpointRouteBuilder MapRagPublicationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/rag/publication-manifest", GetPublicationManifestAsync)
            .WithTags("Rag")
            .RequireContentAccess(WorkspaceRole.Reader, Scopes.PagesRead);

        return app;
    }

    private static async Task<Results<Ok<RagPublicationManifestResponse>, ProblemHttpResult>> GetPublicationManifestAsync(
        [FromQuery] string? space,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        IWorkspaceRepository workspaces,
        GetRagPublicationManifestUseCase useCase,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        var result = await useCase.ExecuteAsync(
            new RagPublicationManifestQuery(workspaceId.Value, space, cursor, limit ?? 100), cancellationToken);

        if (result.Status == RagPublicationManifestStatus.InvalidSpace)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: ProblemTypes.Validation,
                title: "Ongeldige space-parameter.",
                detail: "space moet een korte, kleine-letters slug zijn (a-z, 0-9, '-', '_', '.').");
        }

        IReadOnlyList<RagPublicationManifestItem> items = result.Items
            .Select(item => new RagPublicationManifestItem(
                // Application's RagPublicationManifestEntry -> Contracts'
                // RagPublicationManifestItem (never returning the domain/application
                // record directly from an endpoint).
                item.ContentId,
                item.DocumentType,
                item.DocumentStatus,
                item.Title,
                item.Slug,
                item.CanonicalUrl,
                item.Markdown,
                item.Revision,
                item.Checksum,
                item.Locale,
                item.Space,
                item.UpdatedAt,
                item.PublishedAt,
                item.Retired,
                item.RetiredReason))
            .ToList();

        return TypedResults.Ok(new RagPublicationManifestResponse(items, result.NextCursor));
    }
}

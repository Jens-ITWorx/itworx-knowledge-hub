using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Contracts.Activity;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

public static class AdminAuditEndpoints
{
    public static IEndpointRouteBuilder MapAdminAuditEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/admin/audit-log", async (
            IAuditEventReader reader, [FromQuery] int? limit, [FromQuery] long? before, CancellationToken cancellationToken) =>
        {
            var page = await reader.ListPageAsync(limit ?? 50, before, cancellationToken);
            return Results.Ok(new AdminAuditListResponse(page.Items.Select(item => new AdminAuditItemResponse(
                item.Id, item.ActorKind, item.ActorId, item.Source, item.Action, item.TargetType,
                item.TargetId, item.Summary, item.OccurredAt, item.CorrelationId)).ToArray(), page.NextCursor));
        }).WithTags("Admin").RequireAuthorization(AuthorizationPolicies.RequireAdministrator);
        return app;
    }
}

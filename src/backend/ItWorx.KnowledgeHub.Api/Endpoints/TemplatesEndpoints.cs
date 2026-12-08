using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Contracts.Knowledge;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

public static class TemplatesEndpoints
{
    public static IEndpointRouteBuilder MapTemplatesEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/templates", ListTemplates)
            .WithTags("Templates")
            .RequireAuthorization(AuthorizationPolicies.RequireEditor);

        return app;
    }

    private static Ok<IReadOnlyList<TemplateSummary>> ListTemplates(ITemplateProvider templates)
    {
        IReadOnlyList<TemplateSummary> response = templates.ListTemplates()
            .Select(template => new TemplateSummary(
                template.Key, template.Name, template.DocumentType.ToString(), template.Description))
            .ToList();

        return TypedResults.Ok(response);
    }
}

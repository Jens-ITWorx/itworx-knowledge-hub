using ItWorx.KnowledgeHub.Contracts.Errors;
using Microsoft.AspNetCore.Antiforgery;

namespace ItWorx.KnowledgeHub.Api.Security;

/// <summary>
/// Requires a valid anti-forgery token on cookie-authenticated mutations
/// (docs/12-auth-security.md). Requests authenticated with a bearer token (future
/// service-account API clients) never use cookies and are exempt, matching
/// "Bearer-token calls do not use cookies" in docs/09-api-contract.md.
/// </summary>
public sealed class AntiforgeryEndpointFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var httpContext = context.HttpContext;

        if (httpContext.Request.Headers.Authorization.Count == 0)
        {
            try
            {
                await antiforgery.ValidateRequestAsync(httpContext);
            }
            catch (AntiforgeryValidationException)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    type: ProblemTypes.CsrfValidationFailed,
                    title: "CSRF-validatie mislukt.",
                    detail: "De aanvraag ontbreekt een geldig CSRF-token.");
            }
        }

        return await next(context);
    }
}

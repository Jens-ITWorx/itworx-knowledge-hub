using ItWorx.KnowledgeHub.Contracts.Errors;
using Microsoft.AspNetCore.Antiforgery;

namespace ItWorx.KnowledgeHub.Api.Security;

/// <summary>CSRF validation that cannot be bypassed by a caller-supplied Authorization
/// header. Used by routes that are specifically cookie-authenticated.</summary>
public sealed class StrictAntiforgeryEndpointFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        try
        {
            await antiforgery.ValidateRequestAsync(context.HttpContext);
        }
        catch (AntiforgeryValidationException)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                type: ProblemTypes.CsrfValidationFailed,
                title: "CSRF-validatie mislukt.",
                detail: "De aanvraag ontbreekt een geldig CSRF-token.");
        }

        return await next(context);
    }
}

using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Identity.UseCases;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Contracts.Setup;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

public static class SetupEndpoints
{
    public static IEndpointRouteBuilder MapSetupEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/setup").WithTags("Setup");

        group.MapGet("/status", GetStatusAsync);

        group.MapPost("/complete", CompleteAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .RequireRateLimiting(RateLimitPolicies.Setup);

        return app;
    }

    private static async Task<Ok<SetupStatusResponse>> GetStatusAsync(
        IInstallationRepository installations,
        CancellationToken cancellationToken)
    {
        var complete = await installations.IsSetupCompleteAsync(cancellationToken);
        return TypedResults.Ok(new SetupStatusResponse(!complete));
    }

    private static async Task<Results<Ok<CompleteSetupResponse>, ProblemHttpResult>> CompleteAsync(
        [FromBody] CompleteSetupRequest request,
        CompleteFirstRunSetupUseCase useCase,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;

        CompleteFirstRunSetupResult result;
        try
        {
            result = await useCase.ExecuteAsync(
                new CompleteFirstRunSetupCommand(
                    request.WorkspaceName,
                    request.DisplayName,
                    request.Email,
                    request.Password,
                    correlationId),
                cancellationToken);
        }
        catch (ArgumentException ex)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: ProblemTypes.Validation,
                title: "Ongeldige invoer.",
                detail: ex.Message);
        }

        return result.Status switch
        {
            CompleteFirstRunSetupStatus.Success => TypedResults.Ok(
                new CompleteSetupResponse(result.WorkspaceId!.Value, result.UserId!.Value)),

            CompleteFirstRunSetupStatus.AlreadyCompleted => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                type: ProblemTypes.SetupAlreadyCompleted,
                title: "Installatie is al voltooid.",
                detail: "De eerste installatie is al eerder afgerond."),


            CompleteFirstRunSetupStatus.EmailAlreadyInUse => TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: ProblemTypes.Validation,
                title: "Ongeldige invoer.",
                detail: "Dit e-mailadres is al in gebruik."),

            _ => TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: ProblemTypes.Validation,
                title: "Ongeldige invoer.",
                detail: string.Join(" ", result.Errors))
        };
    }
}

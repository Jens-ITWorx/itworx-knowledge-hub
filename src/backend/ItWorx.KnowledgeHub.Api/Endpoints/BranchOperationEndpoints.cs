using System.Security.Claims;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Application.Knowledge.UseCases;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Contracts.Knowledge;
using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

/// <summary>
/// Status and label changes on a page and all its non-trashed descendants (ADR-047).
/// Editors and administrators only, through a cookie session with CSRF and the
/// <c>curation</c> rate limit, exactly like workspace-wide label operations (ADR-044).
/// </summary>
public static class BranchOperationEndpoints
{
    public static IEndpointRouteBuilder MapBranchOperationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/branch-operations").WithTags("Knowledge curation")
            .RequireAuthorization(AuthorizationPolicies.RequireEditor);
        group.MapGet("", ListAsync);
        group.MapPost("/preview", PreviewAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .RequireRateLimiting(RateLimitPolicies.Curation);
        group.MapPost("", ApplyAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .RequireRateLimiting(RateLimitPolicies.Curation);
        group.MapPost("/{operationId:guid}/undo", UndoAsync)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .RequireRateLimiting(RateLimitPolicies.Curation);
        return app;
    }

    private static async Task<IResult> ListAsync(
        int? limit, IWorkspaceRepository workspaces, IBranchOperationRepository repository, CancellationToken cancellationToken)
    {
        if (await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken) is not { } workspaceId)
        {
            return NoWorkspace();
        }

        var items = await repository.ListOperationsAsync(workspaceId, limit ?? 20, cancellationToken);
        return TypedResults.Ok(new BranchOperationListResponse(items.Select(item => new BranchOperationSummaryResponse(
            item.Id, KindName(item.Kind), item.RootPageId, item.RootTitle, item.TargetStatus?.ToString(), item.Labels,
            item.AffectedPageCount, item.SkippedPageCount, item.CreatedByName, item.CreatedAt, item.UndoneAt)).ToList()));
    }

    private static async Task<IResult> PreviewAsync(
        BranchOperationRequest request,
        IWorkspaceRepository workspaces,
        PreviewBranchOperationUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var (command, problem) = await ToCommandAsync(request, workspaces, principal, context, cancellationToken);
        if (command is null)
        {
            return problem!;
        }

        var outcome = await useCase.ExecuteAsync(command, cancellationToken);
        return outcome.Status is BranchOperationStatus.Applied or BranchOperationStatus.NothingToChange
            ? TypedResults.Ok(new BranchOperationPreviewResponse(outcome.BranchPageCount, outcome.AffectedPageCount, outcome.SkippedPageCount, outcome.SamplePageTitles))
            : ToProblem(outcome);
    }

    private static async Task<IResult> ApplyAsync(
        BranchOperationRequest request,
        IWorkspaceRepository workspaces,
        ApplyBranchOperationUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var (command, problem) = await ToCommandAsync(request, workspaces, principal, context, cancellationToken);
        if (command is null)
        {
            return problem!;
        }

        var outcome = await useCase.ExecuteAsync(command, cancellationToken);
        return outcome.Status == BranchOperationStatus.Applied
            ? TypedResults.Ok(new BranchOperationResponse(outcome.OperationId!.Value, outcome.BranchPageCount, outcome.AffectedPageCount, outcome.SkippedPageCount, outcome.SamplePageTitles))
            : ToProblem(outcome);
    }

    private static async Task<IResult> UndoAsync(
        Guid operationId,
        IWorkspaceRepository workspaces,
        UndoBranchOperationUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken) is not { } workspaceId)
        {
            return NoWorkspace();
        }

        var outcome = await useCase.ExecuteAsync(workspaceId, operationId, CurrentUserId(principal), CorrelationId(context), cancellationToken);
        return outcome.Status switch
        {
            UndoBranchOperationStatus.Undone => TypedResults.Ok(new UndoBranchOperationResponse(outcome.RestoredPageCount, outcome.SkippedPageCount)),
            UndoBranchOperationStatus.NotFound => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound, title: "Takbewerking niet gevonden."),
            UndoBranchOperationStatus.AlreadyUndone => Conflict("Deze takbewerking is al ongedaan gemaakt."),
            _ => Conflict("Een pagina werd tegelijk gewijzigd. Probeer het opnieuw.")
        };
    }

    private static async Task<(BranchOperationCommand? Command, IResult? Problem)> ToCommandAsync(
        BranchOperationRequest request, IWorkspaceRepository workspaces, ClaimsPrincipal principal, HttpContext context, CancellationToken cancellationToken)
    {
        BranchOperationKind? kind = request.Kind switch
        {
            "set-status" => BranchOperationKind.SetStatus,
            "add-labels" => BranchOperationKind.AddLabels,
            "remove-labels" => BranchOperationKind.RemoveLabels,
            _ => null
        };
        if (kind is null)
        {
            return (null, Invalid("kind moet set-status, add-labels of remove-labels zijn."));
        }

        DocumentStatus? status = null;
        if (kind == BranchOperationKind.SetStatus)
        {
            if (!Enum.TryParse<DocumentStatus>(request.Status, ignoreCase: true, out var parsed)
                || !Enum.IsDefined(parsed) || int.TryParse(request.Status, out _))
            {
                return (null, Invalid("Kies een geldige status."));
            }

            status = parsed;
        }

        if (await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken) is not { } workspaceId)
        {
            return (null, NoWorkspace());
        }

        return (new BranchOperationCommand(
            workspaceId, request.RootPageId, kind.Value, status, request.Labels, CurrentUserId(principal), CorrelationId(context)), null);
    }

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult ToProblem(BranchOperationOutcome outcome) => outcome.Status switch
    {
        BranchOperationStatus.NotFound => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound, title: "Pagina niet gevonden."),
        BranchOperationStatus.NothingToChange => Invalid("Geen enkele pagina in deze tak verandert; er is niets gewijzigd."),
        BranchOperationStatus.Conflict => Conflict(outcome.Error),
        _ => Invalid(outcome.Error)
    };

    private static string KindName(BranchOperationKind kind) => kind switch
    {
        BranchOperationKind.SetStatus => "set-status",
        BranchOperationKind.AddLabels => "add-labels",
        _ => "remove-labels"
    };

    private static Guid CurrentUserId(ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private static string? CorrelationId(HttpContext context) =>
        context.Items[CorrelationIdMiddleware.ItemKey] as string;

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult Invalid(string? detail) =>
        TypedResults.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation, title: "Ongeldige aanvraag.", detail: detail);

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult Conflict(string? detail) =>
        TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, type: ProblemTypes.ConcurrencyConflict, title: "Conflict.", detail: detail);

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult NoWorkspace() =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound, title: "Geen werkruimte gevonden.");
}

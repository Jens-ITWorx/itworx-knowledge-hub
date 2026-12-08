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
/// Content curation (M12, ADR-044). Every workspace member can see the label list and
/// the review overview. Editors and administrators can rename, merge, remove and undo
/// labels across the workspace.
/// </summary>
public static class KnowledgeCurationEndpoints
{
    public const int DefaultDueAfterDays = 180;

    public static IEndpointRouteBuilder MapKnowledgeCurationEndpoints(this IEndpointRouteBuilder app)
    {
        var tags = app.MapGroup("/api/v1/tags").WithTags("Knowledge curation");
        tags.MapGet("", ListTagsAsync).RequireAuthorization(AuthorizationPolicies.RequireReader);
        tags.MapGet("/operations", ListOperationsAsync).RequireAuthorization(AuthorizationPolicies.RequireEditor);
        tags.MapPost("/operations/preview", PreviewAsync)
            .RequireAuthorization(AuthorizationPolicies.RequireEditor)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .RequireRateLimiting(RateLimitPolicies.Curation);
        tags.MapPost("/operations", ApplyAsync)
            .RequireAuthorization(AuthorizationPolicies.RequireEditor)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .RequireRateLimiting(RateLimitPolicies.Curation);
        tags.MapPost("/operations/{operationId:guid}/undo", UndoAsync)
            .RequireAuthorization(AuthorizationPolicies.RequireEditor)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .RequireRateLimiting(RateLimitPolicies.Curation);

        var review = app.MapGroup("/api/v1/pages").WithTags("Knowledge curation")
            .RequireAuthorization(AuthorizationPolicies.RequireReader);
        review.MapGet("/review-summary", ReviewSummaryAsync);
        review.MapGet("/review-queue", ReviewQueueAsync);
        return app;
    }

    private static async Task<IResult> ListTagsAsync(
        IWorkspaceRepository workspaces, ITagCurationRepository repository, CancellationToken cancellationToken)
    {
        if (await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken) is not { } workspaceId)
        {
            return NoWorkspace();
        }

        var items = await repository.ListTagsAsync(workspaceId, cancellationToken);
        return TypedResults.Ok(new TagListResponse(
            items.Select(item => new TagUsageResponse(item.Tag, item.ActivePageCount, item.TrashedPageCount)).ToList()));
    }

    private static async Task<IResult> ListOperationsAsync(
        int? limit, IWorkspaceRepository workspaces, ITagCurationRepository repository, CancellationToken cancellationToken)
    {
        if (await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken) is not { } workspaceId)
        {
            return NoWorkspace();
        }

        var items = await repository.ListOperationsAsync(workspaceId, limit ?? 20, cancellationToken);
        return TypedResults.Ok(new TagOperationListResponse(items.Select(item => new TagOperationSummaryResponse(
            item.Id, KindName(item.Kind), item.SourceTags, item.TargetTag, item.AffectedPageCount,
            item.CreatedByName, item.CreatedAt, item.UndoneAt)).ToList()));
    }

    private static async Task<IResult> PreviewAsync(
        TagOperationRequest request,
        IWorkspaceRepository workspaces,
        PreviewTagOperationUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await ToCommandAsync(request, workspaces, principal, context, cancellationToken) is not { } command)
        {
            return InvalidKind();
        }

        var outcome = await useCase.ExecuteAsync(command, cancellationToken);
        return outcome.Status == TagOperationStatus.Invalid
            ? Invalid(outcome.Error)
            : TypedResults.Ok(new TagOperationPreviewResponse(outcome.AffectedPageCount, outcome.SamplePageTitles));
    }

    private static async Task<IResult> ApplyAsync(
        TagOperationRequest request,
        IWorkspaceRepository workspaces,
        ApplyTagOperationUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await ToCommandAsync(request, workspaces, principal, context, cancellationToken) is not { } command)
        {
            return InvalidKind();
        }

        var outcome = await useCase.ExecuteAsync(command, cancellationToken);
        return outcome.Status switch
        {
            TagOperationStatus.Applied => TypedResults.Ok(new TagOperationResponse(outcome.OperationId!.Value, outcome.AffectedPageCount, outcome.SamplePageTitles)),
            TagOperationStatus.NothingToChange => Invalid("Geen enkele pagina heeft deze labels; er is niets gewijzigd."),
            TagOperationStatus.Conflict => Conflict(outcome.Error),
            _ => Invalid(outcome.Error)
        };
    }

    private static async Task<IResult> UndoAsync(
        Guid operationId,
        IWorkspaceRepository workspaces,
        UndoTagOperationUseCase useCase,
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
            UndoTagOperationStatus.Undone => TypedResults.Ok(new UndoTagOperationResponse(outcome.RestoredPageCount, outcome.SkippedPageCount)),
            UndoTagOperationStatus.NotFound => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound, title: "Labelbewerking niet gevonden."),
            UndoTagOperationStatus.AlreadyUndone => Conflict("Deze labelbewerking is al ongedaan gemaakt."),
            _ => Conflict("Een pagina werd tegelijk gewijzigd. Probeer het opnieuw.")
        };
    }

    private static async Task<IResult> ReviewSummaryAsync(
        int? dueAfterDays, IWorkspaceRepository workspaces, IPageReviewQueueReader reader, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        if (DueDays(dueAfterDays) is not { } days)
        {
            return Invalid("dueAfterDays moet tussen 1 en 3650 liggen.");
        }

        if (await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken) is not { } workspaceId)
        {
            return NoWorkspace();
        }

        var summary = await reader.GetSummaryAsync(workspaceId, timeProvider.GetUtcNow().AddDays(-days), cancellationToken);
        return TypedResults.Ok(new ReviewSummaryResponse(summary.Never, summary.Outdated, summary.Due, summary.Current, days));
    }

    private static async Task<IResult> ReviewQueueAsync(
        string? state,
        int? dueAfterDays,
        string? cursor,
        int? limit,
        IWorkspaceRepository workspaces,
        IPageReviewQueueReader reader,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        ReviewQueueState? queueState = state switch
        {
            "never" => ReviewQueueState.Never,
            "outdated" => ReviewQueueState.Outdated,
            "due" => ReviewQueueState.Due,
            _ => null
        };
        if (queueState is null)
        {
            return Invalid("state moet never, outdated of due zijn.");
        }

        if (DueDays(dueAfterDays) is not { } days)
        {
            return Invalid("dueAfterDays moet tussen 1 en 3650 liggen.");
        }

        if (await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken) is not { } workspaceId)
        {
            return NoWorkspace();
        }

        var result = await reader.ListAsync(workspaceId, queueState.Value, timeProvider.GetUtcNow().AddDays(-days), cursor, limit ?? 50, cancellationToken);
        if (result is null)
        {
            return Invalid("Ongeldige cursor.");
        }

        return TypedResults.Ok(new ReviewQueueResponse(
            result.Items.Select(item => new ReviewQueueItemResponse(
                item.PageId, item.Title, item.Slug, item.DocumentType.ToString(), item.ParentTitle, item.UpdatedAt,
                item.CurrentRevisionNumber, item.ReviewedAt, item.ReviewedRevisionNumber)).ToList(),
            result.NextCursor));
    }

    private static async Task<TagOperationCommand?> ToCommandAsync(
        TagOperationRequest request, IWorkspaceRepository workspaces, ClaimsPrincipal principal, HttpContext context, CancellationToken cancellationToken)
    {
        TagOperationKind? kind = request.Kind switch
        {
            "rename" => TagOperationKind.Rename,
            "remove" => TagOperationKind.Remove,
            _ => null
        };
        if (kind is null || await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken) is not { } workspaceId)
        {
            return null;
        }

        return new TagOperationCommand(
            workspaceId, kind.Value, request.SourceTags ?? [], request.TargetTag, CurrentUserId(principal), CorrelationId(context));
    }

    private static int? DueDays(int? value) => value switch
    {
        null => DefaultDueAfterDays,
        >= 1 and <= 3650 => value,
        _ => null
    };

    private static string KindName(TagOperationKind kind) => kind == TagOperationKind.Rename ? "rename" : "remove";

    private static Guid CurrentUserId(ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private static string? CorrelationId(HttpContext context) =>
        context.Items[CorrelationIdMiddleware.ItemKey] as string;

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult InvalidKind() =>
        Invalid("kind moet rename of remove zijn.");

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult Invalid(string? detail) =>
        TypedResults.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation, title: "Ongeldige aanvraag.", detail: detail);

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult Conflict(string? detail) =>
        TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, type: ProblemTypes.ConcurrencyConflict, title: "Conflict.", detail: detail);

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult NoWorkspace() =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound, title: "Geen werkruimte gevonden.");
}

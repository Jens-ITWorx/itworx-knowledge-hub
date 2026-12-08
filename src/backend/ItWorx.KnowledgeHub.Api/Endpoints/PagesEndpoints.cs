using System.Security.Claims;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Knowledge;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Application.Knowledge.UseCases;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Contracts.Knowledge;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

public static class PagesEndpoints
{
    public static IEndpointRouteBuilder MapPagesEndpoints(this IEndpointRouteBuilder app)
    {
        // No group-level blanket policy: GetPageAsync/CreatePageAsync/UpdatePageAsync
        // below accept either a cookie session or a scoped service-account bearer
        // token (docs/09-api-contract.md, M6), which requires each of those routes to
        // carry its own explicit authorization metadata rather than inheriting one
        // fixed, cookie-only group default — stacking a cookie-only group policy on
        // top of a dual-scheme route policy would silently block every bearer-only
        // caller (ADR-015). Every other route below keeps exactly its prior
        // cookie-only behavior, now stated explicitly per route instead of inherited.
        var group = app.MapGroup("/api/v1/pages").WithTags("Pages");

        group.MapGet("/roots", GetRootsAsync).RequireContentAccess(WorkspaceRole.Reader, Scopes.PagesRead);
        group.MapGet("/{pageId:guid}", GetPageAsync).RequireContentAccess(WorkspaceRole.Reader, Scopes.PagesRead);
        group.MapGet("/{pageId:guid}/children", GetChildrenAsync).RequireContentAccess(WorkspaceRole.Reader, Scopes.PagesRead);
        group.MapGet("/{pageId:guid}/revisions", GetRevisionsAsync).RequireContentAccess(WorkspaceRole.Reader, Scopes.PagesRead);
        group.MapGet("/{pageId:guid}/revisions/{revisionNumber:long}", GetRevisionAsync).RequireContentAccess(WorkspaceRole.Reader, Scopes.PagesRead);
        group.MapGet("/{pageId:guid}/backlinks", GetBacklinksAsync).RequireContentAccess(WorkspaceRole.Reader, Scopes.PagesRead);
        group.MapPost("/preview", PreviewMarkdownAsync).RequireContentAccess(WorkspaceRole.Reader, Scopes.PagesRead);

        group.MapPost("", CreatePageAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.PagesWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .AddEndpointFilter<IdempotencyEndpointFilter>();

        // Staged creation (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md): the
        // atomic alternative to CreatePageAsync when attachments must be inserted
        // before the page is ever visible to a reader. Idempotency-Key is honored on
        // both begin and commit so a lost response never risks a duplicate session or
        // a duplicate page on client retry.
        group.MapPost("/staged", BeginPageCreationSessionAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.PagesWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .AddEndpointFilter<IdempotencyEndpointFilter>();

        group.MapPost("/staged/{sessionId:guid}/commit", CommitPageCreationSessionAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.PagesWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .AddEndpointFilter<IdempotencyEndpointFilter>();

        group.MapPost("/staged/{sessionId:guid}/discard", DiscardPageCreationSessionAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.PagesWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .AddEndpointFilter<IdempotencyEndpointFilter>();

        group.MapPut("/{pageId:guid}", UpdatePageAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.PagesWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .AddEndpointFilter<IdempotencyEndpointFilter>();

        group.MapPost("/{pageId:guid}/move", MovePageAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.PagesWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .AddEndpointFilter<IdempotencyEndpointFilter>();

        group.MapPost("/{pageId:guid}/trash", TrashPageAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.PagesWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        // Content review is a human editorial act: cookie session only (no service
        // tokens), Editor or Administrator, CSRF and the page ETag.
        group.MapPost("/{pageId:guid}/review", ReviewPageAsync)
            .RequireAuthorization(AuthorizationPolicies.RequireEditor)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapPost("/{pageId:guid}/restore", RestorePageAsync)
            .RequireAuthorization(AuthorizationPolicies.RequireEditor)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapPost("/{pageId:guid}/revisions/{revisionNumber:long}/restore", RestoreRevisionAsync)
            .RequireAuthorization(AuthorizationPolicies.RequireEditor)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        return app;
    }

    private static async Task<Ok<PreviewMarkdownResponse>> PreviewMarkdownAsync(
        [FromBody] PreviewMarkdownRequest request,
        IWorkspaceRepository workspaces,
        LinkResolutionService links,
        IMarkdownRenderer renderer,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Ok(new PreviewMarkdownResponse(renderer.RenderToSafeHtml(request.Markdown ?? string.Empty, new Dictionary<string, ResolvedLinkTarget>())));
        }

        var resolution = await links.ResolveAsync(
            workspaceId.Value, Guid.NewGuid(), 0, request.Markdown ?? string.Empty, cancellationToken);
        return TypedResults.Ok(new PreviewMarkdownResponse(
            renderer.RenderToSafeHtml(request.Markdown ?? string.Empty, resolution.ResolvedTargets)));
    }

    private static async Task<Results<Ok<IReadOnlyList<PageRevisionSummary>>, ProblemHttpResult>> GetRevisionsAsync(
        Guid pageId,
        GetPageRevisionsUseCase useCase,
        CancellationToken cancellationToken)
    {
        var revisions = await useCase.ExecuteAsync(pageId, cancellationToken);
        if (revisions is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.PageNotFound);
        }

        IReadOnlyList<PageRevisionSummary> response = revisions
            .Select(revision => new PageRevisionSummary(
                revision.RevisionNumber,
                revision.Title,
                revision.DocumentType.ToString(),
                revision.DocumentStatus.ToString(),
                revision.AuthoredBy,
                revision.ChangeSummary,
                revision.CreatedAt))
            .ToList();

        return TypedResults.Ok(response);
    }

    private static async Task<Results<Ok<PageRevisionDetailResponse>, ProblemHttpResult>> GetRevisionAsync(
        Guid pageId,
        long revisionNumber,
        GetPageRevisionUseCase useCase,
        CancellationToken cancellationToken)
    {
        var result = await useCase.ExecuteAsync(pageId, revisionNumber, cancellationToken);
        if (result is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        return TypedResults.Ok(new PageRevisionDetailResponse(
            result.Revision.RevisionNumber,
            result.Revision.Title,
            result.Revision.Markdown,
            result.RenderedHtml,
            result.Revision.DocumentType.ToString(),
            result.Revision.DocumentStatus.ToString(),
            result.Revision.AuthoredBy,
            result.Revision.ChangeSummary,
            result.Revision.CreatedAt));
    }

    private static async Task<Results<Ok<PageDetail>, ProblemHttpResult>> RestoreRevisionAsync(
        Guid pageId,
        long revisionNumber,
        RestorePageRevisionUseCase useCase,
        GetPageUseCase getUseCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var ifMatch = ETagHelper.FromHeaderValue(httpContext.Request.Headers.IfMatch);
        if (ifMatch is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status428PreconditionRequired, type: ProblemTypes.Validation);
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await useCase.ExecuteAsync(
            new RestorePageRevisionCommand(pageId, revisionNumber, ifMatch, CurrentUserId(principal), correlationId),
            cancellationToken);

        if (result.Status != PageOperationStatus.Success)
        {
            return ToProblem<PageDetail>(result.Status, result.Errors);
        }

        var detail = await getUseCase.ExecuteAsync(pageId, cancellationToken);
        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(result.ETag!);
        return TypedResults.Ok(ToPageDetail(detail!));
    }

    private static async Task<Results<Ok<BacklinksResponse>, ProblemHttpResult>> GetBacklinksAsync(
        Guid pageId,
        GetPageBacklinksUseCase useCase,
        CancellationToken cancellationToken)
    {
        var sources = await useCase.ExecuteAsync(pageId, cancellationToken);
        if (sources is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.PageNotFound);
        }

        IReadOnlyList<BacklinkEntry> response = sources
            .Select(page => new BacklinkEntry(page.Id, page.TitleValue, page.SlugValue, page.DocumentType.ToString()))
            .ToList();

        return TypedResults.Ok(new BacklinksResponse(response));
    }

    private static async Task<Results<Ok<PageChildrenResponse>, ProblemHttpResult>> GetRootsAsync(
        IWorkspaceRepository workspaces,
        GetPageChildrenUseCase useCase,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        var result = await useCase.ExecuteAsync(workspaceId.Value, null, cursor, limit ?? 50, cancellationToken);
        return TypedResults.Ok(ToChildrenResponse(result));
    }

    private static async Task<Results<Ok<PageDetail>, ProblemHttpResult>> GetPageAsync(
        Guid pageId,
        GetPageUseCase useCase,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await useCase.ExecuteAsync(pageId, cancellationToken);
        if (result is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.PageNotFound);
        }

        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(result.ETag);
        return TypedResults.Ok(ToPageDetail(result));
    }

    private static async Task<Results<Ok<PageChildrenResponse>, ProblemHttpResult>> GetChildrenAsync(
        Guid pageId,
        IWorkspaceRepository workspaces,
        GetPageChildrenUseCase useCase,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        var result = await useCase.ExecuteAsync(workspaceId.Value, pageId, cursor, limit ?? 50, cancellationToken);
        return TypedResults.Ok(ToChildrenResponse(result));
    }

    private static async Task<Results<Ok<PageDetail>, ProblemHttpResult>> CreatePageAsync(
        [FromBody] CreatePageRequest request,
        IWorkspaceRepository workspaces,
        CreatePageUseCase createUseCase,
        GetPageUseCase getUseCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await createUseCase.ExecuteAsync(
            new CreatePageCommand(
                workspaceId.Value,
                request.ParentPageId,
                request.Title,
                request.DocumentType,
                request.Markdown,
                request.TemplateKey,
                request.Tags,
                CurrentUserId(principal),
                correlationId),
            cancellationToken);

        if (result.Status != PageOperationStatus.Success)
        {
            return ToProblem<PageDetail>(result.Status, result.Errors);
        }

        var detail = await getUseCase.ExecuteAsync(result.PageId!.Value, cancellationToken);
        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(result.ETag!);
        return TypedResults.Ok(ToPageDetail(detail!));
    }

    private static async Task<Results<Ok<PageCreationSessionResponse>, ProblemHttpResult>> BeginPageCreationSessionAsync(
        [FromBody] BeginPageCreationSessionRequest request,
        IWorkspaceRepository workspaces,
        BeginPageCreationSessionUseCase useCase,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        var result = await useCase.ExecuteAsync(
            new BeginPageCreationSessionCommand(workspaceId.Value, request.ParentPageId, CurrentUserId(principal)),
            cancellationToken);

        if (result.Status != BeginPageCreationSessionStatus.Success)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: ProblemTypes.Validation,
                detail: "Bovenliggende pagina bestaat niet.");
        }

        return TypedResults.Ok(new PageCreationSessionResponse(result.SessionId!.Value, result.ExpiresAt!.Value));
    }

    private static async Task<Results<Ok<PageDetail>, ProblemHttpResult>> CommitPageCreationSessionAsync(
        Guid sessionId,
        [FromBody] CommitPageCreationSessionRequest request,
        IWorkspaceRepository workspaces,
        CommitPageCreationSessionUseCase commitUseCase,
        GetPageUseCase getUseCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await commitUseCase.ExecuteAsync(
            new CommitPageCreationSessionCommand(
                workspaceId.Value, sessionId, request.Title, request.DocumentType, request.Markdown, request.Tags,
                CurrentUserId(principal), correlationId),
            cancellationToken);

        if (result.Status != PageOperationStatus.Success)
        {
            if (result.Status == PageOperationStatus.NotFound)
            {
                return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.StagingSessionNotFound);
            }

            if (result.Status == PageOperationStatus.ConcurrencyConflict)
            {
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    type: ProblemTypes.StagingSessionClosed,
                    title: "Sessie niet meer open.",
                    detail: string.Join(" ", result.Errors));
            }

            return ToProblem<PageDetail>(result.Status, result.Errors);
        }

        var detail = await getUseCase.ExecuteAsync(result.PageId!.Value, cancellationToken);
        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(result.ETag!);
        return TypedResults.Ok(ToPageDetail(detail!));
    }

    private static async Task<Results<Ok<DiscardPageCreationSessionResponse>, ProblemHttpResult>> DiscardPageCreationSessionAsync(
        Guid sessionId,
        IWorkspaceRepository workspaces,
        DiscardPageCreationSessionUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await useCase.ExecuteAsync(workspaceId.Value, sessionId, CurrentUserId(principal), correlationId, cancellationToken);

        return result.Status switch
        {
            DiscardPageCreationSessionStatus.Success => TypedResults.Ok(new DiscardPageCreationSessionResponse(result.AttachmentsRemoved)),
            DiscardPageCreationSessionStatus.NotFound => TypedResults.Problem(
                statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.StagingSessionNotFound),
            _ => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                type: ProblemTypes.StagingSessionClosed,
                title: "Sessie is al gepubliceerd en kan niet meer worden verwijderd.")
        };
    }

    private static async Task<Results<Ok<PageDetail>, ProblemHttpResult>> UpdatePageAsync(
        Guid pageId,
        [FromBody] UpdatePageRequest request,
        UpdatePageUseCase updateUseCase,
        GetPageUseCase getUseCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var ifMatch = ETagHelper.FromHeaderValue(httpContext.Request.Headers.IfMatch);
        if (ifMatch is null)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status428PreconditionRequired,
                type: ProblemTypes.Validation,
                title: "If-Match vereist.",
                detail: "Deze bewerking vereist een If-Match-header met de huidige ETag.");
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await updateUseCase.ExecuteAsync(
            new UpdatePageCommand(
                pageId,
                request.Title,
                request.Markdown,
                request.DocumentType,
                request.DocumentStatus,
                request.ChangeSummary,
                request.Tags,
                ifMatch,
                CurrentUserId(principal),
                correlationId),
            cancellationToken);

        if (result.Status != PageOperationStatus.Success)
        {
            return ToProblem<PageDetail>(result.Status, result.Errors);
        }

        var detail = await getUseCase.ExecuteAsync(pageId, cancellationToken);
        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(result.ETag!);
        return TypedResults.Ok(ToPageDetail(detail!));
    }

    private static async Task<Results<Ok<PageDetail>, ProblemHttpResult>> MovePageAsync(
        Guid pageId,
        [FromBody] MovePageRequest request,
        MovePageUseCase moveUseCase,
        GetPageUseCase getUseCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var ifMatch = ETagHelper.FromHeaderValue(httpContext.Request.Headers.IfMatch);
        if (ifMatch is null)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status428PreconditionRequired,
                type: ProblemTypes.Validation,
                title: "If-Match vereist.");
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await moveUseCase.ExecuteAsync(
            new MovePageCommand(pageId, request.NewParentPageId, request.AfterSiblingId, ifMatch, CurrentUserId(principal), correlationId),
            cancellationToken);

        if (result.Status != PageOperationStatus.Success)
        {
            return ToProblem<PageDetail>(result.Status, result.Errors);
        }

        var detail = await getUseCase.ExecuteAsync(pageId, cancellationToken);
        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(result.ETag!);
        return TypedResults.Ok(ToPageDetail(detail!));
    }

    private static async Task<Results<Ok, ProblemHttpResult>> TrashPageAsync(
        Guid pageId,
        TrashPageUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var ifMatch = ETagHelper.FromHeaderValue(httpContext.Request.Headers.IfMatch);
        if (ifMatch is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status428PreconditionRequired, type: ProblemTypes.Validation);
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await useCase.ExecuteAsync(
            new TrashPageCommand(pageId, ifMatch, CurrentUserId(principal), correlationId), cancellationToken);

        return result.Status == PageOperationStatus.Success
            ? TypedResults.Ok()
            : ToProblem<Ok>(result.Status, result.Errors);
    }

    private static async Task<Results<Ok<PageDetail>, ProblemHttpResult>> ReviewPageAsync(
        Guid pageId,
        ReviewPageUseCase useCase,
        GetPageUseCase getUseCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var ifMatch = ETagHelper.FromHeaderValue(httpContext.Request.Headers.IfMatch);
        if (ifMatch is null)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status428PreconditionRequired,
                type: ProblemTypes.Validation,
                title: "If-Match vereist.",
                detail: "Een controle geldt voor één versie: stuur de ETag van de gelezen versie mee.");
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await useCase.ExecuteAsync(
            new ReviewPageCommand(pageId, ifMatch, CurrentUserId(principal), correlationId), cancellationToken);
        if (result.Status != PageOperationStatus.Success)
        {
            return ToProblem<PageDetail>(result.Status, result.Errors);
        }

        var detail = await getUseCase.ExecuteAsync(pageId, cancellationToken);
        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(result.ETag!);
        return TypedResults.Ok(ToPageDetail(detail!));
    }

    private static async Task<Results<Ok, ProblemHttpResult>> RestorePageAsync(
        Guid pageId,
        RestorePageUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var ifMatch = ETagHelper.FromHeaderValue(httpContext.Request.Headers.IfMatch);
        if (ifMatch is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status428PreconditionRequired, type: ProblemTypes.Validation);
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await useCase.ExecuteAsync(
            new RestorePageCommand(pageId, ifMatch, CurrentUserId(principal), correlationId), cancellationToken);

        return result.Status == PageOperationStatus.Success
            ? TypedResults.Ok()
            : ToProblem<Ok>(result.Status, result.Errors);
    }

    private static ProblemHttpResult ToProblem<T>(PageOperationStatus status, IReadOnlyList<string> errors) =>
        status switch
        {
            PageOperationStatus.NotFound => TypedResults.Problem(
                statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.PageNotFound, title: "Pagina niet gevonden."),
            PageOperationStatus.Trashed => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict, type: ProblemTypes.PageTrashed, title: "Pagina staat in de prullenbak."),
            PageOperationStatus.ConcurrencyConflict => TypedResults.Problem(
                statusCode: StatusCodes.Status412PreconditionFailed,
                type: ProblemTypes.ConcurrencyConflict,
                title: "Versieconflict.",
                detail: "Een andere gebruiker heeft deze pagina intussen gewijzigd."),
            PageOperationStatus.ManagedBySource => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict, type: ProblemTypes.PageManagedBySource, title: "Beheerd vanuit Gitea.", detail: string.Join(" ", errors)),
            PageOperationStatus.Cycle => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict, type: ProblemTypes.PageCycle, title: "Ongeldige verplaatsing.", detail: string.Join(" ", errors)),
            _ => TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: ProblemTypes.Validation,
                title: "Ongeldige aanvraag.",
                detail: string.Join(" ", errors))
        };

    private static PageChildrenResponse ToChildrenResponse(PageChildrenResult result) =>
        new(
            result.Items.Select(item => ToPageSummary(item.Page, item.HasChildren)).ToList(),
            result.NextCursor);

    private static PageSummary ToPageSummary(Page page, bool hasChildren) =>
        new(
            page.Id,
            page.ParentPageId,
            page.TitleValue,
            page.SlugValue,
            page.DocumentType.ToString(),
            page.DocumentStatus.ToString(),
            hasChildren,
            page.UpdatedAt);

    private static PageDetail ToPageDetail(PageDetailResult result) =>
        new(
            result.Page.Id,
            result.Page.WorkspaceId,
            result.Page.ParentPageId,
            result.Page.TitleValue,
            result.Page.SlugValue,
            result.Page.Markdown,
            result.RenderedHtml,
            result.Page.DocumentType.ToString(),
            result.Page.DocumentStatus.ToString(),
            result.Page.CurrentRevisionNumber,
            result.Page.Tags,
            result.Breadcrumb.Select(page => new BreadcrumbEntry(page.Id, page.TitleValue)).ToList(),
            result.Page.CreatedBy,
            result.Page.UpdatedBy,
            result.Page.CreatedAt,
            result.Page.UpdatedAt,
            result.Page.PublishedAt,
            result.Page.TrashedAt,
            result.ETag,
            result.Page.ReviewedBy is { } reviewedBy && result.Page.ReviewedAt is { } reviewedAt
                && result.Page.ReviewedRevisionNumber is { } reviewedRevision
                ? new PageReviewInfo(reviewedBy, result.ReviewerDisplayName, reviewedAt, reviewedRevision, result.Page.IsReviewCurrent)
                : null,
            result.Origin is { } origin
                ? new PageOriginInfo("gitea", origin.Repository, origin.Path, origin.CommitSha, origin.State.ToString(), result.OriginWebUrl)
                : null);

    private static Guid CurrentUserId(ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
}

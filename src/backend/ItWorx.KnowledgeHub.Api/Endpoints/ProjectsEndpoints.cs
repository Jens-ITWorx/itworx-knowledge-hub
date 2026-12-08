using System.Security.Claims;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Knowledge;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Attachments.UseCases;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Projects;
using ItWorx.KnowledgeHub.Application.Projects.UseCases;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Contracts.Projects;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Projects;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

public static class ProjectsEndpoints
{
    public static IEndpointRouteBuilder MapProjectsEndpoints(this IEndpointRouteBuilder app)
    {
        // See PagesEndpoints.cs's identical comment: no group-level blanket policy
        // because some routes below accept either a cookie session or a scoped
        // service-account bearer token (ADR-015).
        var group = app.MapGroup("/api/v1/projects").WithTags("Projects");

        group.MapGet("", ListAsync).RequireContentAccess(WorkspaceRole.Reader, Scopes.ProjectsRead);
        group.MapGet("/totals", GetTotalsAsync).RequireContentAccess(WorkspaceRole.Reader, Scopes.ProjectsRead);
        group.MapGet("/{projectId:guid}", GetAsync).RequireContentAccess(WorkspaceRole.Reader, Scopes.ProjectsRead);
        group.MapGet("/{projectId:guid}/context", GetContextAsync).RequireContentAccess(WorkspaceRole.Reader, Scopes.ProjectsRead);
        group.MapGet("/{projectId:guid}/updates", GetUpdatesAsync).RequireAuthorization(AuthorizationPolicies.RequireReader);
        group.MapGet("/{projectId:guid}/milestones", GetMilestonesAsync).RequireAuthorization(AuthorizationPolicies.RequireReader);

        // Unlike every other content-creation/update endpoint in this API (Pages,
        // Decisions, Runbooks all use RequireContentAccess + IdempotencyEndpointFilter
        // for create, and Pages' own UpdatePageAsync uses the same for update), Create
        // and Update here were both still cookie-only — meaning the documented,
        // selectable `projects:write` scope (docs/09-api-contract.md, docs/guides/
        // service-accounts-en-automatisering.md) was entirely unusable by any service
        // account, for either action. Found while trying to publish real project
        // dossiers via a scoped automation token (docs/v2/server-enrichment/): Create
        // alone was not enough, since CreateProjectRequest only carries the four core
        // fields (name/summary/priority/currentStateMarkdown) — repository/live URLs,
        // dates and technologies only exist on UpdateProjectRequest. Fixed both to
        // match the established pattern exactly. Secondary lifecycle endpoints below
        // (status/documents/milestones) deliberately keep the narrower cookie-only
        // policy for now, matching DecisionsEndpoints' own accept/reject/withdraw —
        // not touched by this fix, no proven need yet.
        group.MapPost("", CreateAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.ProjectsWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .AddEndpointFilter<IdempotencyEndpointFilter>();

        group.MapPut("/{projectId:guid}", UpdateAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.ProjectsWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .AddEndpointFilter<IdempotencyEndpointFilter>();

        group.MapPost("/{projectId:guid}/icon", SetIconAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.ProjectsWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(SetProjectIconUseCase.MaximumIconBytes + 64 * 1024));

        group.MapPost("/{projectId:guid}/status", ChangeStatusAsync)
            .RequireAuthorization(AuthorizationPolicies.RequireEditor)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapPost("/{projectId:guid}/documents", LinkDocumentAsync)
            .RequireAuthorization(AuthorizationPolicies.RequireEditor)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapDelete("/documents/{documentId:guid}", UnlinkDocumentAsync)
            .RequireAuthorization(AuthorizationPolicies.RequireEditor)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapPost("/{projectId:guid}/updates", CreateUpdateAsync)
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.ProjectUpdatesAppend)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .AddEndpointFilter<IdempotencyEndpointFilter>();

        group.MapPost("/{projectId:guid}/milestones", CreateMilestoneAsync)
            .RequireAuthorization(AuthorizationPolicies.RequireEditor)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapPut("/milestones/{milestoneId:guid}", UpdateMilestoneAsync)
            .RequireAuthorization(AuthorizationPolicies.RequireEditor)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        return app;
    }

    private static async Task<Ok<ProjectListResponse>> ListAsync(
        IWorkspaceRepository workspaces,
        ListProjectsUseCase useCase,
        [FromQuery] string? status,
        [FromQuery] string? priority,
        [FromQuery] Guid? ownerId,
        [FromQuery] string? search,
        [FromQuery] DateTimeOffset? updatedAfter,
        [FromQuery] string? sort,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Ok(new ProjectListResponse([], null, 0));
        }

        var result = await useCase.ExecuteAsync(
            workspaceId.Value, status, priority, ownerId, search, updatedAfter, sort, cursor, limit ?? 50, cancellationToken);
        return TypedResults.Ok(new ProjectListResponse(
            result.Items.Select(ToProjectSummary).ToList(), result.NextCursor, result.TotalCount));
    }

    private static async Task<Ok<ProjectCatalogTotalsResponse>> GetTotalsAsync(
        IWorkspaceRepository workspaces,
        GetProjectCatalogTotalsUseCase useCase,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Ok(new ProjectCatalogTotalsResponse(0, 0));
        }

        var totals = await useCase.ExecuteAsync(workspaceId.Value, cancellationToken);
        return TypedResults.Ok(new ProjectCatalogTotalsResponse(totals.TotalCount, totals.ActiveCount));
    }

    private static async Task<Results<Ok<ProjectDetail>, ProblemHttpResult>> GetAsync(
        Guid projectId, GetProjectOverviewUseCase useCase, HttpContext httpContext, CancellationToken cancellationToken)
    {
        var result = await useCase.ExecuteAsync(projectId, cancellationToken);
        if (result is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.ProjectNotFound);
        }

        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(result.ETag);
        return TypedResults.Ok(ToProjectDetail(result));
    }

    private static async Task<Results<Ok<ProjectContextResponse>, ProblemHttpResult>> GetContextAsync(
        Guid projectId,
        GetProjectContextUseCase useCase,
        [FromQuery] int? updates,
        [FromQuery] int? decisions,
        [FromQuery] int? documents,
        CancellationToken cancellationToken)
    {
        var result = await useCase.ExecuteAsync(projectId, updates ?? 10, decisions ?? 10, documents ?? 10, cancellationToken);
        if (result is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.ProjectNotFound);
        }

        return TypedResults.Ok(new ProjectContextResponse(
            new ProjectContextProjectSummary(
                result.Project.Id, result.Project.Name, result.Project.Status.ToString(), result.Project.Summary,
                result.Project.CurrentStateMarkdown, result.Project.UpdatedAt),
            result.RecentUpdates.Select(update => new ProjectUpdateSummary(
                update.Id, update.Category.ToString(), update.Title, update.SummaryMarkdown, update.VerificationStatus.ToString(),
                update.ActorId, update.OccurredAt, update.CommitSha, update.ReleaseTag, update.IssueIdentifier, update.Url,
                update.PageId, update.DecisionRecordId, update.MilestoneId, update.AttachmentReferenceId, update.SupersedesUpdateId))
                .ToList(),
            result.ActiveMilestones.Select(milestone => new ProjectMilestoneSummary(
                milestone.Id, milestone.Name, milestone.State.ToString(),
                milestone.TargetDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                milestone.CompletionDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                milestone.Summary, milestone.SuccessCriteria, string.Empty))
                .ToList(),
            result.Decisions.Select(decision => new ProjectDecisionSummary(
                decision.Id, decision.DecisionNumber, decision.Status.ToString(), decision.Summary))
                .ToList(),
            result.Runbooks.Select(runbook => new ProjectDocumentSummary(
                runbook.Document.Id, runbook.Document.PageId, runbook.PageTitle, runbook.PageSlug, runbook.PageDocumentType,
                runbook.Document.Role.ToString()))
                .ToList(),
            result.Documents.Select(document => new ProjectDocumentSummary(
                document.Document.Id, document.Document.PageId, document.PageTitle, document.PageSlug, document.PageDocumentType,
                document.Document.Role.ToString()))
                .ToList(),
            result.Citations.Select(citation => new CitationResponse(
                citation.Kind, citation.Id, citation.Revision, citation.Title, citation.CanonicalPath, citation.UpdatedAt))
                .ToList(),
            new ProjectContextTruncation(result.Truncated, result.OmittedCounts)));
    }

    private static async Task<Results<Ok<ProjectDetail>, ProblemHttpResult>> CreateAsync(
        [FromBody] CreateProjectRequest request,
        IWorkspaceRepository workspaces,
        CreateProjectUseCase createUseCase,
        GetProjectOverviewUseCase getUseCase,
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
            new CreateProjectCommand(
                workspaceId.Value, request.Name, request.Summary, request.Priority, request.CurrentStateMarkdown,
                request.OwnerId, CurrentUserId(principal), correlationId),
            cancellationToken);

        if (result.Status != OperationStatus.Success)
        {
            return ToProblem<ProjectDetail>(result.Status, result.Errors);
        }

        var detail = await getUseCase.ExecuteAsync(result.Value, cancellationToken);
        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(result.ETag!);
        return TypedResults.Ok(ToProjectDetail(detail!));
    }

    private static async Task<Results<Ok<ProjectIconResponse>, ProblemHttpResult>> SetIconAsync(
        Guid projectId,
        IFormFile file,
        IWorkspaceRepository workspaces,
        SetProjectIconUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var ifMatch = ETagHelper.FromHeaderValue(httpContext.Request.Headers.IfMatch);
        if (ifMatch is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status428PreconditionRequired, type: ProblemTypes.Validation);
        }

        if (file.Length > SetProjectIconUseCase.MaximumIconBytes)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status413PayloadTooLarge,
                type: ProblemTypes.AttachmentTooLarge,
                detail: "Een projecticoon mag maximaal 2 MiB groot zijn.");
        }

        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        await using var stream = file.OpenReadStream();
        var result = await useCase.ExecuteAsync(
            new SetProjectIconCommand(
                workspaceId.Value,
                projectId,
                CurrentUserId(principal),
                file.FileName,
                file.ContentType,
                stream,
                ifMatch,
                httpContext.Items[CorrelationIdMiddleware.ItemKey] as string),
            cancellationToken);

        if (result.Status != SetProjectIconStatus.Success)
        {
            return result.Status switch
            {
                SetProjectIconStatus.NotFound => TypedResults.Problem(
                    statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.ProjectNotFound, title: "Project niet gevonden."),
                SetProjectIconStatus.ConcurrencyConflict => TypedResults.Problem(
                    statusCode: StatusCodes.Status412PreconditionFailed, type: ProblemTypes.ConcurrencyConflict,
                    title: "Versieconflict.", detail: "Het project is intussen gewijzigd. Vernieuw de pagina en probeer opnieuw."),
                SetProjectIconStatus.TooLarge => TypedResults.Problem(
                    statusCode: StatusCodes.Status413PayloadTooLarge, type: ProblemTypes.AttachmentTooLarge,
                    detail: "Een projecticoon mag maximaal 2 MiB groot zijn."),
                SetProjectIconStatus.EmptyFile => TypedResults.Problem(
                    statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation, detail: "Kies een afbeelding."),
                _ => TypedResults.Problem(
                    statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.AttachmentRejected,
                    detail: result.Detail ?? "Kies een geldige PNG-, JPEG-, GIF- of WebP-afbeelding.")
            };
        }

        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(result.ETag!);
        return TypedResults.Ok(new ProjectIconResponse(result.IconAttachmentId!.Value, result.ETag!));
    }

    private static async Task<Results<Ok<ProjectDetail>, ProblemHttpResult>> UpdateAsync(
        Guid projectId,
        [FromBody] UpdateProjectRequest request,
        UpdateProjectUseCase updateUseCase,
        GetProjectOverviewUseCase getUseCase,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var ifMatch = ETagHelper.FromHeaderValue(httpContext.Request.Headers.IfMatch);
        if (ifMatch is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status428PreconditionRequired, type: ProblemTypes.Validation);
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await updateUseCase.ExecuteAsync(
            new UpdateProjectCommand(
                projectId, request.Name, request.Summary, request.Priority, request.CurrentStateMarkdown, request.OwnerId,
                request.StartDate, request.TargetDate, request.CompletionDate, request.RepositoryUrl, request.LiveUrl,
                request.DocumentationUrl, request.IssueTrackerUrl, request.Technologies, ifMatch,
                CurrentUserId(httpContext.User), correlationId),
            cancellationToken);

        if (result.Status != OperationStatus.Success)
        {
            return ToProblem<ProjectDetail>(result.Status, result.Errors);
        }

        var detail = await getUseCase.ExecuteAsync(projectId, cancellationToken);
        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(result.ETag!);
        return TypedResults.Ok(ToProjectDetail(detail!));
    }

    private static async Task<Results<Ok<ProjectDetail>, ProblemHttpResult>> ChangeStatusAsync(
        Guid projectId,
        [FromBody] ChangeProjectStatusRequest request,
        ChangeProjectStatusUseCase useCase,
        GetProjectOverviewUseCase getUseCase,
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
            new ChangeProjectStatusCommand(projectId, request.Status, ifMatch, CurrentUserId(httpContext.User), correlationId),
            cancellationToken);

        if (result.Status != OperationStatus.Success)
        {
            return ToProblem<ProjectDetail>(result.Status, result.Errors);
        }

        var detail = await getUseCase.ExecuteAsync(projectId, cancellationToken);
        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(result.ETag!);
        return TypedResults.Ok(ToProjectDetail(detail!));
    }

    private static async Task<Results<Ok<ProjectDocumentSummary>, ProblemHttpResult>> LinkDocumentAsync(
        Guid projectId,
        [FromBody] LinkProjectDocumentRequest request,
        LinkProjectDocumentUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await useCase.ExecuteAsync(
            new LinkProjectDocumentCommand(projectId, request.PageId, request.Role, CurrentUserId(principal), correlationId),
            cancellationToken);

        if (result.Status != OperationStatus.Success)
        {
            return ToProblem<ProjectDocumentSummary>(result.Status, result.Errors);
        }

        return TypedResults.Ok(new ProjectDocumentSummary(result.Value, request.PageId, string.Empty, string.Empty, string.Empty, request.Role));
    }

    private static async Task<Results<Ok, ProblemHttpResult>> UnlinkDocumentAsync(
        Guid documentId, UnlinkProjectDocumentUseCase useCase, ClaimsPrincipal principal, HttpContext httpContext, CancellationToken cancellationToken)
    {
        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await useCase.ExecuteAsync(
            new UnlinkProjectDocumentCommand(documentId, CurrentUserId(principal), correlationId), cancellationToken);

        return result.Status == OperationStatus.Success ? TypedResults.Ok() : ToProblem<Ok>(result.Status, result.Errors);
    }

    private static async Task<Ok<ProjectUpdateSummary>> CreateUpdateAsync(
        Guid projectId,
        [FromBody] CreateProjectUpdateRequest request,
        CreateProjectUpdateUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await useCase.ExecuteAsync(
            new CreateProjectUpdateCommand(
                projectId, request.Category, request.Title, request.SummaryMarkdown, request.VerificationStatus,
                request.OccurredAt, request.CommitSha, request.ReleaseTag, request.IssueIdentifier, request.Url,
                request.PageId, request.DecisionRecordId, request.MilestoneId, request.AttachmentReferenceId,
                request.SupersedesUpdateId, CurrentUserId(principal), correlationId),
            cancellationToken);

        return TypedResults.Ok(new ProjectUpdateSummary(
            result.Value, request.Category, request.Title, request.SummaryMarkdown, request.VerificationStatus,
            CurrentUserId(principal), DateTimeOffset.UtcNow, request.CommitSha, request.ReleaseTag, request.IssueIdentifier,
            request.Url, request.PageId, request.DecisionRecordId, request.MilestoneId, request.AttachmentReferenceId,
            request.SupersedesUpdateId));
    }

    private static async Task<Ok<ProjectUpdatesResponse>> GetUpdatesAsync(
        Guid projectId, GetProjectUpdatesUseCase useCase, [FromQuery] string? cursor, [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        var result = await useCase.ExecuteAsync(projectId, cursor, limit ?? 25, cancellationToken);
        return TypedResults.Ok(new ProjectUpdatesResponse(
            result.Items.Select(update => new ProjectUpdateSummary(
                update.Id, update.Category.ToString(), update.Title, update.SummaryMarkdown, update.VerificationStatus.ToString(),
                update.ActorId, update.OccurredAt, update.CommitSha, update.ReleaseTag, update.IssueIdentifier, update.Url,
                update.PageId, update.DecisionRecordId, update.MilestoneId, update.AttachmentReferenceId, update.SupersedesUpdateId))
                .ToList(),
            result.NextCursor));
    }

    private static async Task<Ok<ProjectMilestoneSummary>> CreateMilestoneAsync(
        Guid projectId,
        [FromBody] CreateProjectMilestoneRequest request,
        CreateProjectMilestoneUseCase createUseCase,
        IProjectRepository projects,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await createUseCase.ExecuteAsync(
            new CreateProjectMilestoneCommand(
                projectId, request.Name, request.TargetDate, request.Summary, request.SuccessCriteria,
                CurrentUserId(principal), correlationId),
            cancellationToken);

        var created = await projects.FindMilestoneAsync(result.Value, cancellationToken);
        var etag = await projects.GetMilestoneETagAsync(result.Value, cancellationToken) ?? string.Empty;
        return TypedResults.Ok(ToMilestoneSummary(created!, etag));
    }

    private static async Task<Ok<IReadOnlyList<ProjectMilestoneSummary>>> GetMilestonesAsync(
        Guid projectId, GetProjectMilestonesUseCase useCase, IProjectRepository projects, CancellationToken cancellationToken)
    {
        var milestones = await useCase.ExecuteAsync(projectId, cancellationToken);
        var summaries = new List<ProjectMilestoneSummary>(milestones.Count);
        foreach (var milestone in milestones)
        {
            var etag = await projects.GetMilestoneETagAsync(milestone.Id, cancellationToken) ?? string.Empty;
            summaries.Add(ToMilestoneSummary(milestone, etag));
        }

        return TypedResults.Ok<IReadOnlyList<ProjectMilestoneSummary>>(summaries);
    }

    private static ProjectMilestoneSummary ToMilestoneSummary(ProjectMilestone milestone, string etag) =>
        new(
            milestone.Id, milestone.Name, milestone.State.ToString(),
            milestone.TargetDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            milestone.CompletionDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            milestone.Summary, milestone.SuccessCriteria, etag);

    private static async Task<Results<Ok<ProjectMilestoneSummary>, ProblemHttpResult>> UpdateMilestoneAsync(
        Guid milestoneId,
        [FromBody] UpdateProjectMilestoneRequest request,
        UpdateProjectMilestoneUseCase useCase,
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
            new UpdateProjectMilestoneCommand(
                milestoneId, request.Name, request.TargetDate, request.Summary, request.SuccessCriteria, request.State,
                ifMatch, CurrentUserId(httpContext.User), correlationId),
            cancellationToken);

        if (result.Status != OperationStatus.Success)
        {
            return ToProblem<ProjectMilestoneSummary>(result.Status, result.Errors);
        }

        httpContext.Response.Headers.ETag = ETagHelper.ToHeaderValue(result.ETag!);
        return TypedResults.Ok(new ProjectMilestoneSummary(
            milestoneId, request.Name, request.State, request.TargetDate, null, request.Summary, request.SuccessCriteria, result.ETag!));
    }

    private static ProblemHttpResult ToProblem<T>(OperationStatus status, IReadOnlyList<string> errors) =>
        status switch
        {
            OperationStatus.NotFound => TypedResults.Problem(
                statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.ProjectNotFound, title: "Project niet gevonden."),
            OperationStatus.ConcurrencyConflict => TypedResults.Problem(
                statusCode: StatusCodes.Status412PreconditionFailed, type: ProblemTypes.ConcurrencyConflict,
                title: "Versieconflict.", detail: "Een andere gebruiker heeft dit intussen gewijzigd."),
            OperationStatus.InvalidTransition => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict, type: ProblemTypes.ProjectInvalidTransition,
                title: "Ongeldige statusovergang.", detail: string.Join(" ", errors)),
            _ => TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation,
                title: "Ongeldige aanvraag.", detail: string.Join(" ", errors))
        };

    private static ProjectSummary ToProjectSummary(Domain.Projects.Project project) =>
        new(project.Id, project.Name, project.Slug, project.Summary, project.Status.ToString(), project.Priority.ToString(),
            project.OwnerId, project.RepositoryUrl, project.LiveUrl, project.UpdatedAt, project.IconAttachmentReferenceId);

    private static ProjectDetail ToProjectDetail(ProjectOverviewResult result) =>
        new(
            result.Project.Id, result.Project.Name, result.Project.Slug, result.Project.Summary,
            result.Project.Status.ToString(), result.Project.Priority.ToString(), result.Project.CurrentStateMarkdown,
            result.Project.OwnerId,
            result.Project.StartDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            result.Project.TargetDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            result.Project.CompletionDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            result.Project.RepositoryUrl, result.Project.LiveUrl, result.Project.DocumentationUrl, result.Project.IssueTrackerUrl,
            result.Project.Technologies,
            result.Documents.Select(document => new ProjectDocumentSummary(
                document.Document.Id, document.Document.PageId, document.PageTitle, document.PageSlug, document.PageDocumentType,
                document.Document.Role.ToString())).ToList(),
            result.RecentUpdates.Select(update => new ProjectUpdateSummary(
                update.Id, update.Category.ToString(), update.Title, update.SummaryMarkdown, update.VerificationStatus.ToString(),
                update.ActorId, update.OccurredAt, update.CommitSha, update.ReleaseTag, update.IssueIdentifier, update.Url,
                update.PageId, update.DecisionRecordId, update.MilestoneId, update.AttachmentReferenceId, update.SupersedesUpdateId))
                .ToList(),
            result.Milestones.Select(milestone => new ProjectMilestoneSummary(
                milestone.Id, milestone.Name, milestone.State.ToString(),
                milestone.TargetDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                milestone.CompletionDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                milestone.Summary, milestone.SuccessCriteria, string.Empty))
                .ToList(),
            result.Decisions.Select(decision => new ProjectDecisionSummary(
                decision.Id, decision.DecisionNumber, decision.Status.ToString(), decision.Summary))
                .ToList(),
            result.Project.CreatedAt, result.Project.UpdatedAt, result.ETag, result.Project.IconAttachmentReferenceId);

    private static Guid CurrentUserId(ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
}

public sealed record ProjectUpdatesResponse(IReadOnlyList<ItWorx.KnowledgeHub.Contracts.Projects.ProjectUpdateSummary> Items, string? NextCursor);

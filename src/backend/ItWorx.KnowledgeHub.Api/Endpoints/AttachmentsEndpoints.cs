using System.Net.Http.Headers;
using System.Security.Claims;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Attachments.UseCases;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Contracts.Attachments;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Domain.Attachments;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

public static class AttachmentsEndpoints
{
    public static IEndpointRouteBuilder MapAttachmentsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/attachments/{attachmentId:guid}/content", GetContentAsync)
            .WithTags("Attachments")
            .RequireContentAccess(WorkspaceRole.Reader, Scopes.AttachmentsRead);

        app.MapGet("/api/v1/pages/{pageId:guid}/attachments", ListForPageAsync)
            .WithTags("Attachments")
            .RequireContentAccess(WorkspaceRole.Reader, Scopes.AttachmentsRead);

        app.MapPost("/api/v1/pages/{pageId:guid}/attachments", UploadAsync)
            .WithTags("Attachments")
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.AttachmentsWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .DisableAntiforgery(); // The double-submit CSRF check is our own
                                   // AntiforgeryEndpointFilter (header-based, same as
                                   // every other mutation) — ASP.NET Core's built-in
                                   // form antiforgery targets a different mechanism
                                   // and is not used anywhere in this codebase.

        // Staged upload (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md): the
        // same real, immediately-addressable attachment as the page-scoped upload
        // above, just owned by an open page-creation session instead of an existing
        // page until that session's commit re-points ownership atomically.
        app.MapPost("/api/v1/pages/staged/{sessionId:guid}/attachments", UploadStagedAsync)
            .WithTags("Attachments")
            .RequireContentAccess(WorkspaceRole.Editor, Scopes.AttachmentsWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .DisableAntiforgery();

        return app;
    }

    private static async Task<Results<EmptyHttpResult, ProblemHttpResult>> GetContentAsync(
        Guid attachmentId,
        GetAttachmentContentUseCase useCase,
        IWorkspaceRepository workspaces,
        IWorkspaceMembershipRepository memberships,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.AttachmentNotFound);
        }

        var requestor = await ResolveRequestorAsync(workspaceId.Value, memberships, principal, cancellationToken);
        var result = await useCase.ExecuteAsync(workspaceId.Value, attachmentId, requestor, cancellationToken);
        if (result is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.AttachmentNotFound);
        }

        await using var content = result.Content;

        // Inline only for a known-safe raster image; every other type is a download —
        // and the filename is always encoded via ContentDispositionHeaderValue, never
        // raw string interpolation into the header (docs/13-attachments.md: "safe
        // Content-Disposition", "no user-controlled response headers").
        var disposition = new ContentDispositionHeaderValue(
            result.Blob.DeliveryPolicy == AttachmentDeliveryPolicy.InlinePreviewEligible ? "inline" : "attachment")
        {
            FileNameStar = result.Reference.OriginalFilename
        };

        httpContext.Response.ContentType = result.Blob.DetectedMediaType;
        httpContext.Response.Headers.ContentDisposition = disposition.ToString();
        httpContext.Response.Headers.XContentTypeOptions = "nosniff";
        // Private content: cacheable by the browser itself for a short window, never
        // by a shared/intermediate cache.
        httpContext.Response.Headers.CacheControl = "private, max-age=300";

        await content.CopyToAsync(httpContext.Response.Body, cancellationToken);

        return TypedResults.Empty;
    }

    private static async Task<Ok<AttachmentListResponse>> ListForPageAsync(
        Guid pageId,
        GetPageAttachmentsUseCase useCase,
        CancellationToken cancellationToken)
    {
        var results = await useCase.ExecuteAsync(pageId, cancellationToken);

        IReadOnlyList<AttachmentSummary> items = results
            .Select(result => new AttachmentSummary(
                result.Reference.Id,
                result.Reference.OriginalFilename,
                result.Blob?.DetectedMediaType ?? "application/octet-stream",
                result.Blob?.DeliveryPolicy.ToString() ?? "Unknown",
                result.Blob?.ByteLength ?? 0,
                result.Reference.Description,
                result.Reference.AltText,
                result.Reference.CreatedAt))
            .ToList();

        return TypedResults.Ok(new AttachmentListResponse(items));
    }

    private static async Task<Results<Ok<AttachmentSummary>, ProblemHttpResult>> UploadAsync(
        Guid pageId,
        IFormFile file,
        IWorkspaceRepository workspaces,
        UploadAttachmentUseCase useCase,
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

        await using var stream = file.OpenReadStream();
        var result = await useCase.ExecuteAsync(
            new UploadAttachmentCommand(
                workspaceId.Value, AttachmentOwner.ForPage(pageId), file.FileName, file.ContentType, stream,
                CurrentUserId(principal), correlationId),
            cancellationToken);

        return ToUploadResult(result);
    }

    private static async Task<Results<Ok<AttachmentSummary>, ProblemHttpResult>> UploadStagedAsync(
        Guid sessionId,
        IFormFile file,
        IWorkspaceRepository workspaces,
        UploadAttachmentUseCase useCase,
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

        await using var stream = file.OpenReadStream();
        var result = await useCase.ExecuteAsync(
            new UploadAttachmentCommand(
                workspaceId.Value, AttachmentOwner.ForStagingSession(sessionId), file.FileName, file.ContentType, stream,
                CurrentUserId(principal), correlationId),
            cancellationToken);

        return ToUploadResult(result);
    }

    private static Results<Ok<AttachmentSummary>, ProblemHttpResult> ToUploadResult(UploadAttachmentResult result)
    {
        if (result.Status != UploadAttachmentStatus.Success)
        {
            return result.Status switch
            {
                UploadAttachmentStatus.PageNotFound => TypedResults.Problem(
                    statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.PageNotFound),
                UploadAttachmentStatus.StagingSessionNotFound => TypedResults.Problem(
                    statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.StagingSessionNotFound,
                    detail: "De sessie bestaat niet (meer), is al gepubliceerd/verwijderd, of is verlopen."),
                UploadAttachmentStatus.TooLarge => TypedResults.Problem(
                    statusCode: StatusCodes.Status413PayloadTooLarge, type: ProblemTypes.AttachmentTooLarge, detail: result.Detail),
                UploadAttachmentStatus.Rejected => TypedResults.Problem(
                    statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.AttachmentRejected, detail: result.Detail),
                _ => TypedResults.Problem(
                    statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation, detail: result.Detail)
            };
        }

        return TypedResults.Ok(new AttachmentSummary(
            result.ReferenceId!.Value,
            result.StoredFilename!,
            result.DetectedMediaType!,
            result.DeliveryPolicy!.Value.ToString(),
            result.ByteLength!.Value,
            null,
            null,
            DateTimeOffset.UtcNow));
    }

    private static Guid CurrentUserId(ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);

    /// <summary>Distinguishes a human (cookie-authenticated) requestor, whose workspace
    /// role is resolved live from the database, from a service-account (bearer-token)
    /// requestor — recognized by <see cref="ServiceTokenAuthenticationHandler.ServiceAccountClaimType"/>,
    /// since <see cref="ServiceTokenAuthenticationHandler"/> deliberately reuses the
    /// standard name-identifier claim for the service account's own ID, not a human
    /// user's ID.</summary>
    private static async Task<AttachmentRequestor> ResolveRequestorAsync(
        Guid workspaceId, IWorkspaceMembershipRepository memberships, ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (principal.HasClaim(claim => claim.Type == ServiceTokenAuthenticationHandler.ServiceAccountClaimType))
        {
            return AttachmentRequestor.ServiceAccount;
        }

        var userId = CurrentUserId(principal);
        var role = await memberships.GetRoleAsync(workspaceId, userId, cancellationToken);
        return new AttachmentRequestor(userId, role);
    }
}

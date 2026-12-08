using System.Security.Claims;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Knowledge;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Ingestion;
using ItWorx.KnowledgeHub.Application.Ingestion.UseCases;
using ItWorx.KnowledgeHub.Application.Platform;
using ItWorx.KnowledgeHub.Contracts.Ingestion;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Ingestion;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

public static class IngestionProposalsEndpoints
{
    public static IEndpointRouteBuilder MapIngestionProposalsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/ingestion-proposals").WithTags("Ingestion proposals");
        group.MapPost("", CreateAsync).RequireAuthorization(AuthorizationPolicies.IngestionWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>().AddEndpointFilter<IdempotencyEndpointFilter>();
        group.MapPost("/{proposalId:guid}/sources", UploadSourceAsync).RequireAuthorization(AuthorizationPolicies.IngestionWrite)
            .RequireRateLimiting(RateLimitPolicies.SourceUpload)
            .AddEndpointFilter<AntiforgeryEndpointFilter>().AddEndpointFilter<IdempotencyEndpointFilter>().DisableAntiforgery();
        group.MapPost("/{proposalId:guid}/submit", SubmitManualAsync).RequireAuthorization(AuthorizationPolicies.IngestionWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();
        group.MapGet("", ListAsync).RequireAuthorization(AuthorizationPolicies.IngestionReview);
        // Detail/PATCH are intentionally broader than the review queue for trusted
        // intake submitters; private lifecycle states are still restricted to their
        // submitter and workspace administrators.
        group.MapGet("/{proposalId:guid}", GetAsync).RequireAuthorization(AuthorizationPolicies.IngestionWrite);
        group.MapPatch("/{proposalId:guid}", PatchAsync).RequireAuthorization(AuthorizationPolicies.IngestionWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();
        group.MapPost("/{proposalId:guid}/request-changes", RequestChangesAsync).RequireAuthorization(AuthorizationPolicies.IngestionReview)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();
        group.MapPost("/{proposalId:guid}/approve", ApproveAsync).RequireAuthorization(AuthorizationPolicies.IngestionReview)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();
        group.MapPost("/{proposalId:guid}/reject", RejectAsync).RequireAuthorization(AuthorizationPolicies.IngestionReview)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();
        group.MapPost("/{proposalId:guid}/retry", RetryAsync).RequireAuthorization(AuthorizationPolicies.IngestionWrite)
            .AddEndpointFilter<AntiforgeryEndpointFilter>().AddEndpointFilter<IdempotencyEndpointFilter>();
        group.MapPost("/{proposalId:guid}/publish", PublishAsync).RequireAuthorization(AuthorizationPolicies.IngestionReview)
            .AddEndpointFilter<AntiforgeryEndpointFilter>().AddEndpointFilter<IdempotencyEndpointFilter>();
        return app;
    }

    private static async Task<IResult> CreateAsync([FromBody] CreateIngestionProposalRequest request, IWorkspaceRepository workspaces,
        CreateIngestionProposalUseCase useCase, IIngestionProposalRepository proposals, IngestionMetrics metrics, IPlatformSettingsReader platformSettings,
        ClaimsPrincipal principal, HttpContext context, CancellationToken ct)
    {
        var policy = (await platformSettings.GetEffectiveAsync(ct)).Values.IngestionProposals;
        if (!policy.Enabled) return Disabled();
        if (string.IsNullOrWhiteSpace(context.Request.Headers["Idempotency-Key"].ToString()))
            return Results.Problem(statusCode: 400, detail: "Idempotency-Key-header is vereist.");
        var workspace = await workspaces.GetDefaultWorkspaceIdAsync(ct);
        if (workspace is null) return NotFound();
        IngestionPublication? publication = null;
        if (request.Publication is not null)
        {
            if (!Enum.TryParse<IngestionMutationKind>(request.Publication.MutationKind, true, out var mutationKind))
                return Results.Problem(statusCode: 422, detail: "Ongeldige publicatiemutatie.");
            try
            {
                publication = IngestionPublication.Create(mutationKind, request.Publication.Title, request.Publication.Markdown,
                    request.Publication.DocumentType, request.Publication.DocumentStatus, request.Publication.ParentPageId,
                    request.Publication.TargetPageId, request.Publication.ExpectedTargetETag);
            }
            catch (DomainException ex)
            {
                return Results.Problem(statusCode: 422, detail: ex.Message);
            }
        }
        var result = await useCase.ExecuteAsync(new(workspace.Value, Actor(principal), request.Manifest,
            request.CorrelationId ?? Correlation(context), context.Request.Headers["Idempotency-Key"].ToString(), publication,
            policy.FailedRetryLimit), ct);
        metrics.RecordProposal(result.Status == OperationStatus.Success ? "success" : "failure",
            result.Status == OperationStatus.Success ? "none" : "validation");
        if (result.Status != OperationStatus.Success) return Results.Problem(statusCode: 422, detail: string.Join(' ', result.Errors));
        var detail = await DetailAsync(proposals, workspace.Value, result.Value!, principal, ct);
        context.Response.Headers.ETag = ETagHelper.ToHeaderValue(detail!.ETag);
        return Results.Created($"/api/v1/ingestion-proposals/{detail.Id}", detail);
    }

    private static async Task<IResult> ListAsync(IWorkspaceRepository workspaces, IWorkspaceMembershipRepository memberships,
        IIngestionProposalRepository proposals,
        IPlatformSettingsReader platformSettings, HttpContext context, [FromQuery] string? status, [FromQuery] Guid? cursor,
        [FromQuery] int? limit, [FromQuery] int? page, [FromQuery] int? pageSize, [FromQuery] Guid? projectId,
        [FromQuery] Guid? submitterId, [FromQuery] int? minAgeDays, [FromQuery] string? risk, [FromQuery] string? documentType, CancellationToken ct)
    {
        var policy = (await platformSettings.GetEffectiveAsync(ct)).Values.IngestionProposals;
        if (!policy.Enabled) return Disabled();
        var workspace = await workspaces.GetDefaultWorkspaceIdAsync(ct);
        if (workspace is null) return Results.Ok(new IngestionProposalListResponse([], null, 1, 50, 0, Correlation(context)));
        if (!TryStatus(status, out var parsed)) return Results.Problem(statusCode: 400, detail: "Ongeldige statusfilter.");
        if (!TryRisk(risk, out var parsedRisk)) return Results.Problem(statusCode: 400, detail: "Ongeldige risicofilter.");
        var actorId = Actor(context.User);
        Guid? privateStatusSubmitterId = await memberships.GetRoleAsync(workspace.Value, actorId, ct) == WorkspaceRole.Administrator
            ? null
            : actorId;
        var queuePage = await proposals.ListAsync(new(
            workspace.Value,
            parsed,
            cursor,
            limit ?? 50,
            Math.Clamp(page ?? 1, 1, 10_000),
            pageSize is null ? null : Math.Clamp(pageSize.Value, 1, 100),
            projectId,
            submitterId,
            minAgeDays is null ? null : Math.Clamp(minAgeDays.Value, 0, 3650),
            parsedRisk,
            string.IsNullOrWhiteSpace(documentType) ? null : documentType.Trim(),
            privateStatusSubmitterId), ct);
        var items = queuePage.Items.Select(ToSummary).ToArray();
        return Results.Ok(new IngestionProposalListResponse(items, queuePage.NextCursor, queuePage.Page, queuePage.PageSize, queuePage.Total, Correlation(context)));
    }

    private static async Task<IResult> GetAsync(Guid proposalId, IWorkspaceRepository workspaces, IWorkspaceMembershipRepository memberships,
        IIngestionProposalRepository proposals,
        IPlatformSettingsReader platformSettings, ClaimsPrincipal principal, HttpContext context, CancellationToken ct)
    {
        var policy = (await platformSettings.GetEffectiveAsync(ct)).Values.IngestionProposals;
        if (!policy.Enabled) return Disabled();
        var workspace = await workspaces.GetDefaultWorkspaceIdAsync(ct);
        if (workspace is null) return NotFound();
        var proposal = await proposals.FindReadOnlyAsync(workspace.Value, proposalId, ct);
        if (proposal is null || (IsServiceAccount(principal) && proposal.IntegrationActorId != Actor(principal))) return NotFound();
        if (!IsServiceAccount(principal) && IsSubmitterPrivateStatus(proposal.Status)
            && !await IsSubmitterOrAdministratorAsync(proposal, workspace.Value, principal, memberships, ct)) return NotFound();
        var detail = ToDetail(proposal, await proposals.GetETagAsync(workspace.Value, proposalId, ct) ?? string.Empty, Permissions(principal));
        context.Response.Headers.ETag = ETagHelper.ToHeaderValue(detail.ETag);
        return Results.Ok(detail);
    }

    private static async Task<IResult> PatchAsync(Guid proposalId, [FromBody] PatchIngestionProposalRequest request, IWorkspaceRepository workspaces,
        PatchIngestionProposalUseCase useCase, ApplyIngestionProposalAnalysisUseCase analysisUseCase,
        IWorkspaceMembershipRepository memberships, IIngestionProposalRepository proposals, IPlatformSettingsReader platformSettings,
        ClaimsPrincipal principal, HttpContext context, CancellationToken ct)
    {
        var policy = (await platformSettings.GetEffectiveAsync(ct)).Values.IngestionProposals;
        if (!policy.Enabled) return Disabled();
        var workspace = await workspaces.GetDefaultWorkspaceIdAsync(ct); if (workspace is null) return NotFound();
        var proposal = await proposals.FindReadOnlyAsync(workspace.Value, proposalId, ct);
        if (proposal is null || (IsServiceAccount(principal) && proposal.IntegrationActorId != Actor(principal))) return NotFound();
        if (!IsServiceAccount(principal) && IsSubmitterPrivateStatus(proposal.Status)
            && !await IsSubmitterOrAdministratorAsync(proposal, workspace.Value, principal, memberships, ct)) return NotFound();
        if (ETagHelper.FromHeaderValue(context.Request.Headers.IfMatch) is null)
            return Results.Problem(statusCode: 428, detail: "If-Match-header is vereist.");
        OperationResult result;
        if (IsServiceAccount(principal))
        {
            if (request.Manifest is not null || request.Rationale is not null)
                return Results.Problem(statusCode: 403, detail: "Serviceaccounts mogen alleen analyse vastleggen.");
            result = await analysisUseCase.ExecuteAsync(new(workspace.Value, proposalId, Actor(principal), ETag(context), request.Analysis), ct);
        }
        else
        {
            if (request.Analysis is not null)
                return Results.Problem(statusCode: 403, detail: "Analyse is voorbehouden aan het indienende serviceaccount.");
            result = await useCase.ExecuteAsync(new(workspace.Value, proposalId, Actor(principal), ETag(context), request.Manifest, request.Rationale), ct);
        }
        return await ToMutationResult(result, proposals, workspace.Value, proposalId, context, ct);
    }

    private static Task<IResult> RequestChangesAsync(Guid proposalId, [FromBody] IngestionProposalDecisionRequest request, IWorkspaceRepository workspaces,
        DecideIngestionProposalUseCase useCase, IIngestionProposalRepository proposals, IPlatformSettingsReader platformSettings, ClaimsPrincipal principal, HttpContext context, CancellationToken ct) =>
        DecideAsync(IngestionDecision.RequestChanges, proposalId, request, workspaces, useCase, proposals, platformSettings, principal, context, ct);
    private static Task<IResult> ApproveAsync(Guid proposalId, [FromBody] IngestionProposalDecisionRequest request, IWorkspaceRepository workspaces,
        DecideIngestionProposalUseCase useCase, IIngestionProposalRepository proposals, IPlatformSettingsReader platformSettings, ClaimsPrincipal principal, HttpContext context, CancellationToken ct) =>
        DecideAsync(IngestionDecision.Approve, proposalId, request, workspaces, useCase, proposals, platformSettings, principal, context, ct);
    private static Task<IResult> RejectAsync(Guid proposalId, [FromBody] IngestionProposalDecisionRequest request, IWorkspaceRepository workspaces,
        DecideIngestionProposalUseCase useCase, IIngestionProposalRepository proposals, IPlatformSettingsReader platformSettings, ClaimsPrincipal principal, HttpContext context, CancellationToken ct) =>
        DecideAsync(IngestionDecision.Reject, proposalId, request, workspaces, useCase, proposals, platformSettings, principal, context, ct);

    private static async Task<IResult> DecideAsync(IngestionDecision decision, Guid proposalId, IngestionProposalDecisionRequest request, IWorkspaceRepository workspaces,
        DecideIngestionProposalUseCase useCase, IIngestionProposalRepository proposals, IPlatformSettingsReader platformSettings, ClaimsPrincipal principal, HttpContext context, CancellationToken ct)
    {
        var policy = (await platformSettings.GetEffectiveAsync(ct)).Values.IngestionProposals;
        if (!policy.Enabled) return Disabled(); var workspace = await workspaces.GetDefaultWorkspaceIdAsync(ct); if (workspace is null) return NotFound();
        if (ETagHelper.FromHeaderValue(context.Request.Headers.IfMatch) is null)
            return Results.Problem(statusCode: 428, detail: "If-Match-header is vereist.");
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var result = await useCase.ExecuteAsync(new(workspace.Value, proposalId, Actor(principal), ETag(context), decision, request.Comment), ct);
        context.RequestServices.GetRequiredService<IngestionMetrics>().RecordReviewDuration(result.Status == OperationStatus.Success ? "success" : "failure",
            System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds);
        return await ToMutationResult(result, proposals, workspace.Value, proposalId, context, ct);
    }

    private static async Task<IResult> RetryAsync(Guid proposalId, IWorkspaceRepository workspaces, RetryIngestionProposalUseCase useCase,
        IIngestionProposalRepository proposals, IPlatformSettingsReader platformSettings, ClaimsPrincipal principal, HttpContext context, CancellationToken ct)
    {
        var policy = (await platformSettings.GetEffectiveAsync(ct)).Values.IngestionProposals;
        if (!policy.Enabled) return Disabled(); var workspace = await workspaces.GetDefaultWorkspaceIdAsync(ct); if (workspace is null) return NotFound();
        if (ETagHelper.FromHeaderValue(context.Request.Headers.IfMatch) is null)
            return Results.Problem(statusCode: 428, detail: "If-Match-header is vereist.");
        var result = await useCase.ExecuteAsync(new(workspace.Value, proposalId, Actor(principal), ETag(context)), ct);
        return await ToMutationResult(result, proposals, workspace.Value, proposalId, context, ct);
    }

    private static async Task<IResult> PublishAsync(Guid proposalId, IWorkspaceRepository workspaces,
        PublishIngestionProposalUseCase useCase, IIngestionProposalRepository proposals, IngestionMetrics metrics,
        IPlatformSettingsReader platformSettings, ClaimsPrincipal principal, HttpContext context, CancellationToken ct)
    {
        var policy = (await platformSettings.GetEffectiveAsync(ct)).Values.IngestionProposals;
        if (!policy.Enabled) return Disabled();
        if (IsServiceAccount(principal)) return Results.Problem(statusCode: 403, detail: "Serviceaccounts mogen geen voorstellen publiceren.");
        var workspace = await workspaces.GetDefaultWorkspaceIdAsync(ct); if (workspace is null) return NotFound();
        if (ETagHelper.FromHeaderValue(context.Request.Headers.IfMatch) is null)
            return Results.Problem(statusCode: 428, detail: "If-Match-header is vereist.");
        var idempotencyKey = context.Request.Headers["Idempotency-Key"].ToString();
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return Results.Problem(statusCode: 400, detail: "Idempotency-Key-header is vereist.");

        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var result = await useCase.ExecuteAsync(new(workspace.Value, proposalId, ETag(context), idempotencyKey,
            Actor(principal), Correlation(context)), ct);
        metrics.RecordStageDuration("publication", result.Status == IngestionProposalResultStatus.Success ? "success" : "failure",
            System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds);
        metrics.RecordPublication(result.Status == IngestionProposalResultStatus.Success ? "success" : "failure",
            result.Status == IngestionProposalResultStatus.Success ? "none" : "rejected");
        if (result.Status != IngestionProposalResultStatus.Success) return result.Status switch
        {
            IngestionProposalResultStatus.NotFound => NotFound(),
            IngestionProposalResultStatus.ConcurrencyConflict => Results.Problem(statusCode: 412, type: IngestionProblemTypes.ConcurrencyConflict, title: "Versieconflict."),
            IngestionProposalResultStatus.InvalidTransition => Results.Problem(statusCode: 409, type: IngestionProblemTypes.InvalidTransition, detail: string.Join(' ', result.Errors ?? [])),
            IngestionProposalResultStatus.StaleTarget => Results.Problem(statusCode: 409, type: IngestionProblemTypes.StaleTarget,
                title: "Publicatiedoel is gewijzigd.", detail: "Het voorstel is teruggezet naar de reviewwachtrij."),
            _ => Results.Problem(statusCode: 422, detail: string.Join(' ', result.Errors ?? []))
        };

        var detail = await DetailAsync(proposals, workspace.Value, proposalId, principal, ct);
        if (detail is null) return NotFound();
        context.Response.Headers.ETag = ETagHelper.ToHeaderValue(detail.ETag);
        return Results.Ok(detail);
    }

    private static async Task<IResult> UploadSourceAsync(Guid proposalId, IFormFile file, IWorkspaceRepository workspaces,
        StageIngestionProposalSourceUseCase useCase, IIngestionProposalRepository proposals, IngestionMetrics metrics,
        IPlatformSettingsReader platformSettings, ClaimsPrincipal principal, HttpContext context, CancellationToken ct)
    {
        var policy = (await platformSettings.GetEffectiveAsync(ct)).Values.IngestionProposals;
        if (!policy.Enabled) return Disabled(); var workspace = await workspaces.GetDefaultWorkspaceIdAsync(ct); if (workspace is null) return NotFound();
        if (ETagHelper.FromHeaderValue(context.Request.Headers.IfMatch) is null)
            return Results.Problem(statusCode: 428, detail: "If-Match-header is vereist.");
        if (file.Length > policy.MaximumSourceBytes) return Results.Problem(statusCode: 413, detail: "Bron is groter dan de toegestane limiet.");
        await using var source = file.OpenReadStream();
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var result = await useCase.ExecuteAsync(new(workspace.Value, proposalId, Actor(principal), file.FileName, file.ContentType,
            source, Correlation(context), policy.MaximumSourceCount, ETag(context), ActorKind(principal), AuditSource(principal)), ct);
        metrics.RecordStageDuration("source_staging", result.Status == OperationStatus.Success ? "success" : "failure",
            System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds);
        if (result.Status != OperationStatus.Success) return await ToMutationResult(result, proposals, workspace.Value, proposalId, context, ct);
        var detail = await DetailAsync(proposals, workspace.Value, proposalId, principal, ct);
        if (detail is null) return NotFound();
        context.Response.Headers.ETag = ETagHelper.ToHeaderValue(detail.ETag);
        return Results.Ok(detail);
    }

    private static async Task<IResult> SubmitManualAsync(Guid proposalId, IWorkspaceRepository workspaces,
        SubmitManualIngestionProposalUseCase useCase, IIngestionProposalRepository proposals,
        IPlatformSettingsReader platformSettings, ClaimsPrincipal principal, HttpContext context, CancellationToken ct)
    {
        var policy = (await platformSettings.GetEffectiveAsync(ct)).Values.IngestionProposals;
        if (!policy.Enabled) return Disabled();
        if (IsServiceAccount(principal)) return Results.Forbid();
        var workspace = await workspaces.GetDefaultWorkspaceIdAsync(ct);
        if (workspace is null) return NotFound();
        if (ETagHelper.FromHeaderValue(context.Request.Headers.IfMatch) is null)
            return Results.Problem(statusCode: 428, detail: "If-Match-header is vereist.");
        var result = await useCase.ExecuteAsync(new(workspace.Value, proposalId, Actor(principal), ETag(context)), ct);
        return await ToMutationResult(result, proposals, workspace.Value, proposalId, context, ct);
    }

    private static async Task<IResult> ToMutationResult(OperationResult result, IIngestionProposalRepository proposals, Guid workspaceId, Guid proposalId, HttpContext context, CancellationToken ct)
    {
        if (result.Status != OperationStatus.Success) return result.Status switch
        {
            OperationStatus.NotFound => NotFound(),
            OperationStatus.ConcurrencyConflict => Results.Problem(statusCode: 412, type: IngestionProblemTypes.ConcurrencyConflict, title: "Versieconflict."),
            OperationStatus.InvalidTransition => Results.Problem(statusCode: 409, type: IngestionProblemTypes.InvalidTransition, detail: string.Join(' ', result.Errors)),
            _ => Validation(result)
        };
        var detail = await DetailAsync(proposals, workspaceId, proposalId, context.User, ct);
        if (detail is null) return NotFound();
        context.Response.Headers.ETag = ETagHelper.ToHeaderValue(detail.ETag);
        return TypedResults.Ok(detail);
    }

    private static async Task<IngestionProposalDetail?> DetailAsync(IIngestionProposalRepository proposals, Guid workspaceId, Guid id, ClaimsPrincipal principal, CancellationToken ct)
    { var proposal = await proposals.FindAsync(workspaceId, id, ct); return proposal is null ? null : ToDetail(proposal, await proposals.GetETagAsync(workspaceId, id, ct) ?? string.Empty, Permissions(principal)); }
    private static IngestionProposalSummary ToSummary(IngestionProposal p) => new(p.Id, p.CorrelationId, p.Status.ToString(), p.RevisionNumber, p.Sources.Count,
        p.SubmittedByUserId, CreatedAt(p), Destination(p), Metadata(p), p.Publication?.MutationKind.ToString());
    private static IngestionProposalDetail ToDetail(IngestionProposal p, string etag, IngestionProposalPermissions permissions) => new(p.Id, p.CorrelationId, p.Status.ToString(), p.RevisionNumber,
        p.Manifest, p.Analysis, p.ReviewerComment, p.RetryCount, p.MaxPublishRetries, p.IsRetryEligible,
        p.FailedLifecycleStatus?.ToString(), p.FailedProcessingStage?.ToString(), p.FailureErrorType, p.FailureMessage,
        p.Sources.Select(s => new IngestionProposalSourceDetail(s.Id, s.FileName, s.MimeType, s.ByteSize, s.DigestSha256, s.ScanResult, s.AttachmentReferenceId)).ToArray(),
        p.Revisions.Select(r => new IngestionProposalRevisionDetail(r.RevisionNumber, r.Status.ToString(), r.Operation, r.ActorId, r.OccurredAt)).ToArray(), etag,
        p.PublishedPageId, p.PublishedPageRevisionNumber, p.SubmittedByUserId, CreatedAt(p), Destination(p), Metadata(p), p.Publication?.MutationKind.ToString(),
        p.Sources.Select(s => new IngestionProposalSourceDetail(s.Id, s.FileName, s.MimeType, s.ByteSize, s.DigestSha256, s.ScanResult, s.AttachmentReferenceId)).ToArray(),
        p.Publication?.ExpectedTargetETag, [], [], [], [],
        p.Publication is null ? null : new IngestionProposalDiff(null, p.Publication.Markdown, null), permissions);
    private static DateTimeOffset CreatedAt(IngestionProposal proposal) => proposal.Revisions.OrderBy(revision => revision.RevisionNumber).Select(revision => revision.OccurredAt).First();
    private static IngestionProposalDestination? Destination(IngestionProposal proposal) => proposal.Publication is null ? null : new(proposal.Publication.TargetPageId, proposal.Publication.ParentPageId, proposal.Publication.Title);
    private static IngestionProposalMetadata Metadata(IngestionProposal proposal) => new(proposal.Publication?.DocumentType, proposal.Publication?.DocumentStatus, null, null);
    private static IngestionProposalPermissions Permissions(ClaimsPrincipal principal) => IsServiceAccount(principal) ? new(false, false, false) : new(true, true, true);
    private static bool IsSubmitterPrivateStatus(IngestionProposalStatus status) =>
        status is IngestionProposalStatus.Received or IngestionProposalStatus.ChangesRequested;
    private static async Task<bool> IsSubmitterOrAdministratorAsync(IngestionProposal proposal, Guid workspaceId,
        ClaimsPrincipal principal, IWorkspaceMembershipRepository memberships, CancellationToken cancellationToken)
    {
        var actorId = Actor(principal);
        if (proposal.SubmittedByUserId == actorId) return true;
        return await memberships.GetRoleAsync(workspaceId, actorId, cancellationToken) == WorkspaceRole.Administrator;
    }
    private static IResult Disabled() => Results.Problem(statusCode: 404, type: IngestionProblemTypes.FeatureDisabled);
    private static IResult NotFound() => Results.Problem(statusCode: 404, type: IngestionProblemTypes.NotFound);
    private static IResult Validation(OperationResult result) => Results.Problem(statusCode: 422, detail: string.Join(' ', result.Errors));
    private static bool TryStatus(string? raw, out IngestionProposalStatus? status) { status = null; if (string.IsNullOrWhiteSpace(raw)) return true; if (!Enum.TryParse<IngestionProposalStatus>(raw, true, out var value)) return false; status = value; return true; }
    private static bool TryRisk(string? raw, out string? risk) { risk = null; if (string.IsNullOrWhiteSpace(raw)) return true; if (raw is "low" or "medium" or "high") { risk = raw; return true; } return false; }
    private static Guid Actor(ClaimsPrincipal principal) => Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private static bool IsServiceAccount(ClaimsPrincipal principal) => principal.Identity?.AuthenticationType == ServiceTokenAuthenticationDefaults.Scheme;
    private static AuditActorKind ActorKind(ClaimsPrincipal principal) => IsServiceAccount(principal) ? AuditActorKind.ServiceAccount : AuditActorKind.User;
    private static string AuditSource(ClaimsPrincipal principal) => IsServiceAccount(principal) ? "api" : "web";
    private static string ETag(HttpContext context) => ETagHelper.FromHeaderValue(context.Request.Headers.IfMatch) ?? string.Empty;
    private static string Correlation(HttpContext context) => context.Items[CorrelationIdMiddleware.ItemKey] as string ?? "ingestion";
}

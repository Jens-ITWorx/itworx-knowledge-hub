using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Knowledge;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Jobs;
using ItWorx.KnowledgeHub.Application.Sources;
using ItWorx.KnowledgeHub.Application.Sources.UseCases;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Contracts.Sources;
using ItWorx.KnowledgeHub.Domain.Sources;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

/// <summary>Administrator management of Gitea document sources (M13, ADR-045). The token
/// itself is operator configuration and never passes through this API.</summary>
public static class GitDocumentSourcesEndpoints
{
    public static IEndpointRouteBuilder MapGitDocumentSourcesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/git-sources").WithTags("Admin")
            .RequireAuthorization(AuthorizationPolicies.RequireAdministrator);
        group.MapGet("", ListAsync);
        group.MapPost("", CreateAsync).AddEndpointFilter<AntiforgeryEndpointFilter>().RequireRateLimiting(RateLimitPolicies.JobCreation);
        group.MapPut("/{sourceId:guid}", ConfigureAsync).AddEndpointFilter<AntiforgeryEndpointFilter>();
        group.MapPost("/{sourceId:guid}/sync", SyncAsync).AddEndpointFilter<AntiforgeryEndpointFilter>().RequireRateLimiting(RateLimitPolicies.JobCreation);
        group.MapGet("/{sourceId:guid}/issues", IssuesAsync);
        group.MapPost("/{sourceId:guid}/documents/{pageId:guid}/resolve", ResolveAsync).AddEndpointFilter<AntiforgeryEndpointFilter>();
        return app;
    }

    private static async Task<IResult> ListAsync(
        IWorkspaceRepository workspaces, IGitDocumentSourceRepository sources, IGitRepositoryReader reader,
        GitDocumentSyncOptions options, CancellationToken cancellationToken)
    {
        if (await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken) is not { } workspaceId)
        {
            return NoWorkspace();
        }

        var items = await sources.ListAsync(workspaceId, cancellationToken);
        var issues = await sources.CountIssuesAsync(items.Select(item => item.Id).ToArray(), cancellationToken);
        return TypedResults.Ok(new GitDocumentSourceListResponse(
            reader.IsConfigured,
            options.IntervalHours,
            items.Select(item => ToResponse(item, issues.GetValueOrDefault(item.Id))).ToList()));
    }

    private static async Task<IResult> CreateAsync(
        CreateGitDocumentSourceRequest request, IWorkspaceRepository workspaces, GitDocumentSourceAdministration administration,
        ClaimsPrincipal principal, HttpContext context, CancellationToken cancellationToken)
    {
        if (await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken) is not { } workspaceId)
        {
            return NoWorkspace();
        }

        var outcome = await administration.CreateAsync(workspaceId, request.Repository, request.Branch, request.IncludePaths,
            CurrentUserId(principal), CorrelationId(context), cancellationToken);
        return outcome.Status == GitSourceStatus.Success ? TypedResults.Ok(ToResponse(outcome.Source!, 0)) : ToProblem(outcome);
    }

    private static async Task<IResult> ConfigureAsync(
        Guid sourceId, ConfigureGitDocumentSourceRequest request, IWorkspaceRepository workspaces, GitDocumentSourceAdministration administration,
        ClaimsPrincipal principal, HttpContext context, CancellationToken cancellationToken)
    {
        if (await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken) is not { } workspaceId)
        {
            return NoWorkspace();
        }

        var ifMatch = ETagHelper.FromHeaderValue(context.Request.Headers.IfMatch);
        if (ifMatch is null || !int.TryParse(ifMatch, NumberStyles.None, CultureInfo.InvariantCulture, out var version))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status428PreconditionRequired, type: ProblemTypes.Validation, title: "If-Match ontbreekt.");
        }

        var outcome = await administration.ConfigureAsync(workspaceId, sourceId, version, request.Branch, request.IncludePaths, request.Enabled,
            CurrentUserId(principal), CorrelationId(context), cancellationToken);
        return outcome.Status == GitSourceStatus.Success ? TypedResults.Ok(ToResponse(outcome.Source!, 0)) : ToProblem(outcome);
    }

    private static async Task<IResult> SyncAsync(
        Guid sourceId, IWorkspaceRepository workspaces, GitDocumentSyncScheduler scheduler, IGitRepositoryReader reader,
        ClaimsPrincipal principal, HttpContext context, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken) is not { } workspaceId)
        {
            return NoWorkspace();
        }

        if (!reader.IsConfigured)
        {
            return ToProblem(new GitSourceOutcome(GitSourceStatus.NotConfigured, null, "Gitea is niet geconfigureerd op de server."));
        }

        // One manual sync per source per minute: a double click queues one job.
        var key = $"gitea-sync-manual:{sourceId:N}:{clock.GetUtcNow():yyyyMMddTHHmm}";
        var result = await scheduler.QueueNowAsync(workspaceId, sourceId, CurrentUserId(principal), key, CorrelationId(context), cancellationToken);
        return result switch
        {
            null => NotFound(),
            { Status: EnqueueJobStatus.Created, Job: { } job } => TypedResults.Accepted((string?)null, new GitSyncQueuedResponse(job.Id, false)),
            { Status: EnqueueJobStatus.Existing, Job: { } job } => TypedResults.Accepted((string?)null, new GitSyncQueuedResponse(job.Id, true)),
            _ => TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests, type: ProblemTypes.Validation, title: "De takenwachtrij is vol. Probeer het later opnieuw.")
        };
    }

    private static async Task<IResult> IssuesAsync(
        Guid sourceId, IWorkspaceRepository workspaces, IGitDocumentSourceRepository sources, CancellationToken cancellationToken)
    {
        if (await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken) is not { } workspaceId
            || await sources.FindAsync(workspaceId, sourceId, cancellationToken) is null)
        {
            return NotFound();
        }

        var issues = await sources.ListIssuesAsync(sourceId, cancellationToken);
        return TypedResults.Ok(new GitDocumentIssueListResponse(issues
            .Select(issue => new GitDocumentIssueResponse(issue.PageId, issue.Title, issue.Path, issue.State.ToString(), issue.UpdatedAt)).ToList()));
    }

    private static async Task<IResult> ResolveAsync(
        Guid sourceId, Guid pageId, ResolveGitDocumentRequest request, IWorkspaceRepository workspaces,
        GitDocumentSourceAdministration administration, ClaimsPrincipal principal, HttpContext context, CancellationToken cancellationToken)
    {
        bool? takeSource = request.Resolution switch { "take-source" => true, "detach" => false, _ => null };
        if (takeSource is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation, title: "resolution moet take-source of detach zijn.");
        }

        if (await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken) is not { } workspaceId)
        {
            return NoWorkspace();
        }

        var outcome = await administration.ResolveAsync(workspaceId, sourceId, pageId, takeSource.Value, CurrentUserId(principal), CorrelationId(context), cancellationToken);
        return outcome.Status == GitSourceStatus.Success ? TypedResults.NoContent() : ToProblem(outcome);
    }

    private static GitDocumentSourceResponse ToResponse(GitDocumentSource source, int openIssues)
    {
        GitSyncCountsResponse? counts = null;
        var skippedFiles = new List<GitSyncSkippedFileResponse>();
        if (source.LastResultJson is { } json)
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            int Read(string name) => root.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : 0;
            counts = new GitSyncCountsResponse(Read("created"), Read("updated"), Read("unchanged"), Read("conflicts"), Read("removed"), Read("skipped"));

            // Results recorded before skipped files were kept have no list.
            if (root.TryGetProperty("skippedFiles", out var files) && files.ValueKind == JsonValueKind.Array)
            {
                foreach (var file in files.EnumerateArray())
                {
                    if (file.ValueKind == JsonValueKind.Object
                        && file.TryGetProperty("path", out var path) && path.ValueKind == JsonValueKind.String
                        && file.TryGetProperty("reason", out var reason) && reason.ValueKind == JsonValueKind.String)
                    {
                        skippedFiles.Add(new GitSyncSkippedFileResponse(path.GetString()!, reason.GetString()!));
                    }
                }
            }
        }

        return new GitDocumentSourceResponse(
            source.Id, source.Repository, source.Branch, source.IncludePaths, source.Enabled, source.RootPageId,
            source.LastStatus.ToString(), source.LastErrorCode, source.LastSyncedAt, source.LastCommitSha, source.LastBranch,
            counts, openIssues, source.Version.ToString(CultureInfo.InvariantCulture), skippedFiles);
    }

    private static ProblemHttpResult ToProblem(GitSourceOutcome outcome) => outcome.Status switch
    {
        GitSourceStatus.NotFound => NotFound(),
        GitSourceStatus.Duplicate or GitSourceStatus.InvalidState => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, type: ProblemTypes.Validation, title: "Conflict.", detail: outcome.Error),
        GitSourceStatus.VersionConflict => TypedResults.Problem(statusCode: StatusCodes.Status412PreconditionFailed, type: ProblemTypes.ConcurrencyConflict, title: "Versieconflict.", detail: outcome.Error),
        GitSourceStatus.NotConfigured => TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, type: ProblemTypes.Validation, title: "Gitea niet geconfigureerd.", detail: outcome.Error),
        GitSourceStatus.RepositoryUnavailable => TypedResults.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation, title: "Repository niet bereikbaar.", detail: outcome.Error),
        _ => TypedResults.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.Validation, title: "Ongeldige aanvraag.", detail: outcome.Error)
    };

    private static Guid CurrentUserId(ClaimsPrincipal principal) => Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private static string? CorrelationId(HttpContext context) => context.Items[CorrelationIdMiddleware.ItemKey] as string;

    private static ProblemHttpResult NotFound() =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound, title: "Gitea-bron niet gevonden.");

    private static ProblemHttpResult NoWorkspace() =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound, title: "Geen werkruimte gevonden.");
}

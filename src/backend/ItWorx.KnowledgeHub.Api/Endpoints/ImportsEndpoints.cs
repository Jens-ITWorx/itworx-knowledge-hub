using System.Security.Claims;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Migration.UseCases;
using ItWorx.KnowledgeHub.Contracts.Errors;
using ItWorx.KnowledgeHub.Contracts.Migration;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ItWorx.KnowledgeHub.Api.Endpoints;

/// <summary>
/// LeafWiki import: Administrator-level, since preflight reads an operator-mounted
/// server-side directory (docs/17-leafwiki-migration.md) — but, like every other
/// content-mutating area of this API (Pages, Runbooks, Infrastructure), reachable by
/// either a cookie-authenticated Administrator or a scoped service-account bearer
/// token carrying the documented imports:read/imports:execute scopes (previously
/// defined in Scopes.cs but never actually consumed anywhere — found while running a
/// real migration). TryResolveSourcePath's own directory-boundary check (the
/// candidate path must resolve inside the configured imports root) already enforces
/// the real safety property regardless of which auth mechanism reached it, so
/// widening this does not weaken it.
/// </summary>
public static class ImportsEndpoints
{
    public static IEndpointRouteBuilder MapImportsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/imports").WithTags("Imports");

        group.MapPost("/preflight", PreflightAsync)
            .RequireContentAccess(WorkspaceRole.Administrator, Scopes.ImportsExecute)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapGet("/{jobId:guid}", GetJobAsync)
            .RequireContentAccess(WorkspaceRole.Administrator, Scopes.ImportsRead);

        group.MapPost("/{jobId:guid}/execute", ExecuteAsync)
            .RequireContentAccess(WorkspaceRole.Administrator, Scopes.ImportsExecute)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        group.MapPost("/{jobId:guid}/rollback", RollbackAsync)
            .RequireContentAccess(WorkspaceRole.Administrator, Scopes.ImportsExecute)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        return app;
    }

    private static async Task<Results<Ok<ImportPreflightResponse>, ProblemHttpResult>> PreflightAsync(
        [FromBody] PreflightImportRequest request,
        IWorkspaceRepository workspaces,
        IConfiguration configuration,
        PreflightImportUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
        }

        if (!TryResolveSourcePath(configuration, request.SourceRelativePath, out var sourceRootPath))
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: ProblemTypes.ImportSourceInvalid,
                title: "Ongeldig brondirectory-pad.",
                detail: "Het pad moet binnen de geconfigureerde imports-map liggen.");
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await useCase.ExecuteAsync(
            new PreflightImportCommand(workspaceId.Value, sourceRootPath, request.IdempotencyKey, CurrentUserId(principal), correlationId),
            cancellationToken);

        if (result.Status == PreflightImportStatus.NoApplicableAdapter)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                type: ProblemTypes.ImportNoApplicableAdapter,
                title: "Geen adapter kan deze bron interpreteren.",
                detail: string.Join(" ", result.Blockers));
        }

        var job = result.Job!;
        IReadOnlyList<ImportPlanItemResponse> items = result.Plan?.Items
            .Select(item => new ImportPlanItemResponse(
                item.SourceIdentity, item.Kind.ToString(), item.ProposedTitle, item.ProposedParentSourceIdentity,
                item.Conflict.ToString(), item.ConflictDetail))
            .ToList() ?? [];

        return TypedResults.Ok(new ImportPreflightResponse(
            result.Status.ToString(), job.Id, job.AdapterName, job.DiscoveredCount, job.PlannedCount, items, result.Warnings, result.Blockers));
    }

    private static async Task<Results<Ok<ImportJobSummaryResponse>, ProblemHttpResult>> GetJobAsync(
        Guid jobId, GetImportJobUseCase useCase, CancellationToken cancellationToken)
    {
        var job = await useCase.ExecuteAsync(jobId, cancellationToken);
        if (job is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.ImportJobNotFound);
        }

        return TypedResults.Ok(new ImportJobSummaryResponse(
            job.Id, job.AdapterName, job.Status.ToString(), job.DiscoveredCount, job.PlannedCount,
            job.ImportedCount, job.SkippedCount, job.FailedCount, job.CreatedAt, job.StartedAt, job.CompletedAt));
    }

    private static async Task<Results<Ok<ExecuteImportResponse>, ProblemHttpResult>> ExecuteAsync(
        Guid jobId,
        IConfiguration configuration,
        GetImportJobUseCase getJob,
        ExecuteImportUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var job = await getJob.ExecuteAsync(jobId, cancellationToken);
        if (job is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.ImportJobNotFound);
        }

        // The job itself does not persist which relative path it was preflighted
        // against beyond the fingerprint hash; the caller must supply the same
        // relative path again so it can be re-resolved and re-verified against that
        // recorded fingerprint (never trusted blindly).
        var relativePath = httpContext.Request.Query["sourceRelativePath"].ToString();
        if (!TryResolveSourcePath(configuration, relativePath, out var sourceRootPath))
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity, type: ProblemTypes.ImportSourceInvalid);
        }

        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await useCase.ExecuteAsync(
            new ExecuteImportCommand(jobId, sourceRootPath, CurrentUserId(principal), correlationId), cancellationToken);

        if (result.Status != ExecuteImportStatus.Success)
        {
            return result.Status switch
            {
                ExecuteImportStatus.JobNotFound => TypedResults.Problem(
                    statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.ImportJobNotFound),
                ExecuteImportStatus.SourceChanged => TypedResults.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    type: ProblemTypes.ImportSourceChanged,
                    title: "Bron is gewijzigd sinds de preflight.",
                    detail: "Voer preflight opnieuw uit."),
                _ => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, type: ProblemTypes.Validation)
            };
        }

        return TypedResults.Ok(new ExecuteImportResponse(
            result.Status.ToString(), result.Imported, result.Skipped, result.Failed, result.SourceUnchangedAfterExecution, result.Diagnostics));
    }

    private static async Task<Results<Ok<RollbackImportResponse>, ProblemHttpResult>> RollbackAsync(
        Guid jobId,
        RollbackImportUseCase useCase,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string;
        var result = await useCase.ExecuteAsync(new RollbackImportCommand(jobId, CurrentUserId(principal), correlationId), cancellationToken);

        if (result.Status != RollbackImportStatus.Success)
        {
            return result.Status switch
            {
                RollbackImportStatus.JobNotFound => TypedResults.Problem(
                    statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.ImportJobNotFound),
                _ => TypedResults.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    type: ProblemTypes.Validation,
                    title: "Er is niets om terug te draaien voor deze importtaak.")
            };
        }

        return TypedResults.Ok(new RollbackImportResponse(
            result.Status.ToString(), result.RemovedPages, result.PreservedPages, result.RemovedAttachments));
    }

    private static bool TryResolveSourcePath(IConfiguration configuration, string relativePath, out string resolvedPath)
    {
        resolvedPath = string.Empty;
        try
        {
            var configuredImportsRoot = Path.GetFullPath(
                configuration["KnowledgeHub:Paths:Imports"] ?? Path.Combine(AppContext.BaseDirectory, "imports-data"));
            if (!TryResolveCanonicalDirectory(configuredImportsRoot, out var importsRoot))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(relativePath))
            {
                resolvedPath = importsRoot;
                return true;
            }

            var candidate = Path.GetFullPath(Path.Combine(configuredImportsRoot, relativePath));
            if (!FileSystemPathBoundary.Contains(configuredImportsRoot, candidate))
            {
                return false;
            }

            var relativeCandidate = Path.GetRelativePath(configuredImportsRoot, candidate);
            if (!TryResolveUnlinkedDirectory(importsRoot, relativeCandidate, out resolvedPath))
            {
                resolvedPath = string.Empty;
                return false;
            }

            return true;
        }
        catch (Exception exception) when (exception is ArgumentException
            or IOException
            or UnauthorizedAccessException
            or NotSupportedException
            or System.Security.SecurityException)
        {
            resolvedPath = string.Empty;
            return false;
        }
    }

    private static bool TryResolveCanonicalDirectory(string path, out string canonicalPath)
    {
        var fullPath = Path.GetFullPath(path);
        var volumeRoot = Path.GetPathRoot(fullPath);
        if (string.IsNullOrEmpty(volumeRoot) || !Directory.Exists(volumeRoot))
        {
            canonicalPath = string.Empty;
            return false;
        }

        var current = volumeRoot;
        foreach (var segment in fullPath[volumeRoot.Length..].Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries))
        {
            var next = Path.Combine(current, segment);
            var info = new DirectoryInfo(next);
            if (!info.Exists)
            {
                canonicalPath = string.Empty;
                return false;
            }

            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                var target = info.ResolveLinkTarget(returnFinalTarget: true);
                if (target is null || !Directory.Exists(target.FullName))
                {
                    canonicalPath = string.Empty;
                    return false;
                }

                current = Path.GetFullPath(target.FullName);
            }
            else
            {
                current = Path.GetFullPath(next);
            }
        }

        canonicalPath = current;
        return Directory.Exists(canonicalPath);
    }

    private static bool TryResolveUnlinkedDirectory(string root, string relativePath, out string resolvedPath)
    {
        var candidate = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!FileSystemPathBoundary.Contains(root, candidate) || !Directory.Exists(candidate))
        {
            resolvedPath = string.Empty;
            return false;
        }

        var relativeCandidate = Path.GetRelativePath(root, candidate);
        var current = root;
        if (relativeCandidate != ".")
        {
            foreach (var segment in relativeCandidate.Split(
                [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, segment);
                var info = new DirectoryInfo(current);
                if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    resolvedPath = string.Empty;
                    return false;
                }
            }
        }

        resolvedPath = Path.GetFullPath(current);
        return FileSystemPathBoundary.Contains(root, resolvedPath);
    }

    private static Guid CurrentUserId(ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
}

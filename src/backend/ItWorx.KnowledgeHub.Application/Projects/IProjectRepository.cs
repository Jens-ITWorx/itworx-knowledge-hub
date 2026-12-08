using ItWorx.KnowledgeHub.Domain.Projects;

namespace ItWorx.KnowledgeHub.Application.Projects;

/// <summary>One cursor page of the project catalog. <paramref name="TotalCount"/>
/// counts everything matching the current filters, not the returned page, so the
/// operator sees how much a filter excluded without paging to the end. It is
/// deliberately *not* a substitute for <c>GetCatalogTotalsAsync</c>, which answers
/// the unfiltered dashboard question.</summary>
public sealed record ProjectListPage(IReadOnlyList<Project> Items, string? NextCursor, int TotalCount);

/// <summary>Server-side catalog query. Keeping this at the application boundary
/// prevents the web client from quietly filtering a partial cursor page.</summary>
public sealed record ProjectCatalogQuery(
    ProjectLifecycleStatus? Status,
    ProjectPriority? Priority,
    Guid? OwnerId,
    string? Search,
    DateTimeOffset? UpdatedAfter,
    ProjectCatalogSort Sort);

public enum ProjectCatalogSort { Name, UpdatedAt }

public sealed record ProjectCatalogTotals(int TotalCount, int ActiveCount);

public sealed record ProjectUpdatesPage(IReadOnlyList<ProjectUpdate> Items, string? NextCursor);

/// <summary>Application-facing persistence port for the project hub aggregate family.
/// Concurrency uses the same PostgreSQL <c>xmin</c>-as-opaque-ETag pattern as
/// <c>Knowledge.IPageRepository</c> (docs/08-database-schema.md).</summary>
public interface IProjectRepository
{
    Task<Project?> FindAsync(Guid projectId, CancellationToken cancellationToken);

    Task<string?> GetETagAsync(Guid projectId, CancellationToken cancellationToken);

    Task<Project?> FindForUpdateAsync(Guid projectId, string expectedETag, CancellationToken cancellationToken);

    Task<bool> SlugExistsAsync(Guid workspaceId, string slug, Guid? excludingProjectId, CancellationToken cancellationToken);

    Task<ProjectListPage> ListAsync(
        Guid workspaceId, ProjectCatalogQuery catalogQuery, string? cursor, int limit, CancellationToken cancellationToken);

    Task<ProjectCatalogTotals> GetCatalogTotalsAsync(Guid workspaceId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ProjectDocument>> GetDocumentsAsync(Guid projectId, CancellationToken cancellationToken);

    Task<ProjectDocument?> FindDocumentAsync(Guid documentId, CancellationToken cancellationToken);

    Task<bool> DocumentLinkExistsAsync(
        Guid projectId, Guid pageId, ProjectDocumentRole role, CancellationToken cancellationToken);

    Task<ProjectUpdatesPage> GetUpdatesAsync(Guid projectId, string? cursor, int limit, CancellationToken cancellationToken);

    Task<ProjectUpdate?> FindUpdateAsync(Guid updateId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ProjectMilestone>> GetMilestonesAsync(Guid projectId, CancellationToken cancellationToken);

    Task<ProjectMilestone?> FindMilestoneAsync(Guid milestoneId, CancellationToken cancellationToken);

    Task<string?> GetMilestoneETagAsync(Guid milestoneId, CancellationToken cancellationToken);

    Task<ProjectMilestone?> FindMilestoneForUpdateAsync(Guid milestoneId, string expectedETag, CancellationToken cancellationToken);

    void Add(Project project);

    void AddDocument(ProjectDocument document);

    void RemoveDocument(ProjectDocument document);

    void AddUpdate(ProjectUpdate update);

    void AddMilestone(ProjectMilestone milestone);

    /// <summary>Commits pending changes. Throws
    /// <see cref="Application.Common.ConcurrencyConflictException"/> if any entity
    /// loaded via a <c>*ForUpdateAsync</c> method changed underneath this unit of
    /// work.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

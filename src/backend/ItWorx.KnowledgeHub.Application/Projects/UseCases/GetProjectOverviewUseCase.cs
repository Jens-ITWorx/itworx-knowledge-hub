using ItWorx.KnowledgeHub.Application.Decisions;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Domain.Decisions;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Domain.Projects;

namespace ItWorx.KnowledgeHub.Application.Projects.UseCases;

public sealed record ProjectDocumentView(ProjectDocument Document, string PageTitle, string PageSlug, string PageDocumentType);

/// <summary>
/// The project's bounded context bundle: structured data plus stable citations into
/// linked pages, never a copy of their content (docs/15-project-hub.md "Project
/// context bundle", M5-A05). The default view is concise — only the most recent
/// updates are included, not the full timeline.
/// </summary>
public sealed record ProjectOverviewResult(
    Project Project,
    string ETag,
    IReadOnlyList<ProjectDocumentView> Documents,
    IReadOnlyList<ProjectUpdate> RecentUpdates,
    IReadOnlyList<ProjectMilestone> Milestones,
    IReadOnlyList<DecisionRecord> Decisions);

public sealed class GetProjectOverviewUseCase(IProjectRepository projects, IDecisionRepository decisions, IPageRepository pages)
{
    private const int RecentUpdateCount = 10;

    public async Task<ProjectOverviewResult?> ExecuteAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var project = await projects.FindAsync(projectId, cancellationToken);
        if (project is null)
        {
            return null;
        }

        var etag = await projects.GetETagAsync(projectId, cancellationToken) ?? string.Empty;

        var documentLinks = await projects.GetDocumentsAsync(projectId, cancellationToken);
        var documents = new List<ProjectDocumentView>(documentLinks.Count);
        foreach (var link in documentLinks)
        {
            var page = await pages.FindAsync(link.PageId, cancellationToken);
            if (page is not null)
            {
                documents.Add(new ProjectDocumentView(link, page.TitleValue, page.SlugValue, page.DocumentType.ToString()));
            }
        }

        var updates = await projects.GetUpdatesAsync(projectId, cursor: null, RecentUpdateCount, cancellationToken);
        var milestones = await projects.GetMilestonesAsync(projectId, cancellationToken);
        var decisionRecords = await decisions.ListAsync(
            project.WorkspaceId, projectId, status: null, cursor: null, limit: 100, cancellationToken);

        return new ProjectOverviewResult(project, etag, documents, updates.Items, milestones, decisionRecords.Items);
    }
}

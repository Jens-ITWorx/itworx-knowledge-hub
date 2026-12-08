using ItWorx.KnowledgeHub.Application.Decisions;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Domain.Decisions;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Domain.Projects;

namespace ItWorx.KnowledgeHub.Application.Projects.UseCases;

public sealed record Citation(string Kind, Guid Id, long? Revision, string Title, string CanonicalPath, DateTimeOffset UpdatedAt);

public sealed record ProjectContextResult(
    Project Project,
    IReadOnlyList<ProjectUpdate> RecentUpdates,
    IReadOnlyList<ProjectMilestone> ActiveMilestones,
    IReadOnlyList<DecisionRecord> Decisions,
    IReadOnlyList<ProjectDocumentView> Runbooks,
    IReadOnlyList<ProjectDocumentView> Documents,
    IReadOnlyList<Citation> Citations,
    bool Truncated,
    IReadOnlyDictionary<string, int> OmittedCounts);

/// <summary>
/// The bounded, permission-filtered project context bundle for external/service-
/// account retrieval (docs/09-api-contract.md "Project context",
/// docs/24-mcp-readiness.md "Context bounds", M6-A04) — distinct from
/// <see cref="GetProjectOverviewUseCase"/>'s unbounded UI bundle: this one enforces
/// explicit maximum item counts and reports what it omitted rather than silently
/// truncating.
/// </summary>
public sealed class GetProjectContextUseCase(IProjectRepository projects, IDecisionRepository decisions, IPageRepository pages)
{
    public async Task<ProjectContextResult?> ExecuteAsync(
        Guid projectId, int maxUpdates, int maxDecisions, int maxDocuments, CancellationToken cancellationToken)
    {
        var project = await projects.FindAsync(projectId, cancellationToken);
        if (project is null)
        {
            return null;
        }

        var boundedUpdates = Math.Clamp(maxUpdates, 0, 50);
        var boundedDecisions = Math.Clamp(maxDecisions, 0, 50);
        var boundedDocuments = Math.Clamp(maxDocuments, 0, 50);

        var updatesPage = await projects.GetUpdatesAsync(projectId, cursor: null, boundedUpdates + 1, cancellationToken);
        var updatesTruncated = updatesPage.Items.Count > boundedUpdates;
        var recentUpdates = updatesTruncated ? updatesPage.Items.Take(boundedUpdates).ToList() : updatesPage.Items;

        var allMilestones = await projects.GetMilestonesAsync(projectId, cancellationToken);
        var activeMilestones = allMilestones
            .Where(milestone => milestone.State is ProjectMilestoneState.Planned or ProjectMilestoneState.InProgress)
            .ToList();

        var decisionsPage = await decisions.ListAsync(project.WorkspaceId, projectId, status: null, cursor: null, boundedDecisions + 1, cancellationToken);
        var decisionsTruncated = decisionsPage.Items.Count > boundedDecisions;
        var boundedDecisionsList = decisionsTruncated ? decisionsPage.Items.Take(boundedDecisions).ToList() : decisionsPage.Items;

        var documentLinks = await projects.GetDocumentsAsync(projectId, cancellationToken);
        var documentsTruncated = documentLinks.Count > boundedDocuments;
        var boundedLinks = documentsTruncated ? documentLinks.Take(boundedDocuments).ToList() : documentLinks;

        var documentViews = new List<ProjectDocumentView>();
        var runbookViews = new List<ProjectDocumentView>();
        var citations = new List<Citation>();

        foreach (var link in boundedLinks)
        {
            var page = await pages.FindAsync(link.PageId, cancellationToken);
            if (page is null)
            {
                continue;
            }

            var view = new ProjectDocumentView(link, page.TitleValue, page.SlugValue, page.DocumentType.ToString());
            if (page.DocumentType == DocumentType.Runbook)
            {
                runbookViews.Add(view);
            }
            else
            {
                documentViews.Add(view);
            }

            citations.Add(new Citation("page", page.Id, page.CurrentRevisionNumber, page.TitleValue, $"/knowledge/{page.Id}/{page.SlugValue}", page.UpdatedAt));
        }

        foreach (var decision in boundedDecisionsList)
        {
            var page = await pages.FindAsync(decision.PageId, cancellationToken);
            if (page is not null)
            {
                citations.Add(new Citation("decision", decision.Id, page.CurrentRevisionNumber, page.TitleValue, $"/knowledge/{page.Id}/{page.SlugValue}", decision.UpdatedAt));
            }
        }

        var omittedCounts = new Dictionary<string, int>();
        if (updatesTruncated)
        {
            omittedCounts["updates"] = updatesPage.Items.Count - boundedUpdates;
        }

        if (decisionsTruncated)
        {
            omittedCounts["decisions"] = decisionsPage.Items.Count - boundedDecisions;
        }

        if (documentsTruncated)
        {
            omittedCounts["documents"] = documentLinks.Count - boundedDocuments;
        }

        return new ProjectContextResult(
            project, recentUpdates, activeMilestones, boundedDecisionsList, runbookViews, documentViews,
            citations, omittedCounts.Count > 0, omittedCounts);
    }
}

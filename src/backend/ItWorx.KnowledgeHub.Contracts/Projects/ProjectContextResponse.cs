namespace ItWorx.KnowledgeHub.Contracts.Projects;

public sealed record CitationResponse(string Kind, Guid Id, long? Revision, string Title, string CanonicalPath, DateTimeOffset UpdatedAt);

public sealed record ProjectContextProjectSummary(Guid Id, string Name, string Status, string Summary, string CurrentStateMarkdown, DateTimeOffset UpdatedAt);

public sealed record ProjectContextTruncation(bool Truncated, IReadOnlyDictionary<string, int> OmittedCounts);

/// <summary>The bounded, permission-filtered project context bundle
/// (docs/09-api-contract.md "Project context", M6-A04). Distinct from
/// <see cref="ProjectDetail"/>: this response enforces maximum item counts and
/// reports what was omitted rather than returning everything unbounded.</summary>
public sealed record ProjectContextResponse(
    ProjectContextProjectSummary Project,
    IReadOnlyList<ProjectUpdateSummary> RecentUpdates,
    IReadOnlyList<ProjectMilestoneSummary> ActiveMilestones,
    IReadOnlyList<ProjectDecisionSummary> Decisions,
    IReadOnlyList<ProjectDocumentSummary> Runbooks,
    IReadOnlyList<ProjectDocumentSummary> Documents,
    IReadOnlyList<CitationResponse> Citations,
    ProjectContextTruncation Truncation);

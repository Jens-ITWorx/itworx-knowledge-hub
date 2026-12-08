namespace ItWorx.KnowledgeHub.Contracts.Projects;

public sealed record CreateProjectRequest(string Name, string Summary, string Priority, string CurrentStateMarkdown, Guid OwnerId);

public sealed record UpdateProjectRequest(
    string Name,
    string Summary,
    string Priority,
    string CurrentStateMarkdown,
    Guid OwnerId,
    string? StartDate,
    string? TargetDate,
    string? CompletionDate,
    string? RepositoryUrl,
    string? LiveUrl,
    string? DocumentationUrl,
    string? IssueTrackerUrl,
    IReadOnlyList<string>? Technologies);

public sealed record ChangeProjectStatusRequest(string Status);

public sealed record ProjectIconResponse(Guid IconAttachmentId, string ETag);

public sealed record ProjectSummary(
    Guid Id,
    string Name,
    string Slug,
    string Summary,
    string Status,
    string Priority,
    Guid OwnerId,
    string? RepositoryUrl,
    string? LiveUrl,
    DateTimeOffset UpdatedAt,
    Guid? IconAttachmentId = null);

public sealed record ProjectListResponse(IReadOnlyList<ProjectSummary> Items, string? NextCursor, int TotalCount);

/// <summary>Authoritative workspace totals for dashboard KPIs. These are deliberately
/// independent from any cursor-paginated project catalog response.</summary>
public sealed record ProjectCatalogTotalsResponse(int TotalCount, int ActiveCount);

public sealed record ProjectDocumentSummary(Guid Id, Guid PageId, string PageTitle, string PageSlug, string PageDocumentType, string Role);

public sealed record ProjectUpdateSummary(
    Guid Id,
    string Category,
    string Title,
    string SummaryMarkdown,
    string VerificationStatus,
    Guid ActorId,
    DateTimeOffset OccurredAt,
    string? CommitSha,
    string? ReleaseTag,
    string? IssueIdentifier,
    string? Url,
    Guid? PageId,
    Guid? DecisionRecordId,
    Guid? MilestoneId,
    Guid? AttachmentReferenceId,
    Guid? SupersedesUpdateId);

public sealed record ProjectMilestoneSummary(
    Guid Id,
    string Name,
    string State,
    string? TargetDate,
    string? CompletionDate,
    string Summary,
    string SuccessCriteria,
    string ETag);

public sealed record ProjectDecisionSummary(Guid Id, int DecisionNumber, string Status, string Summary);

public sealed record ProjectDetail(
    Guid Id,
    string Name,
    string Slug,
    string Summary,
    string Status,
    string Priority,
    string CurrentStateMarkdown,
    Guid OwnerId,
    string? StartDate,
    string? TargetDate,
    string? CompletionDate,
    string? RepositoryUrl,
    string? LiveUrl,
    string? DocumentationUrl,
    string? IssueTrackerUrl,
    IReadOnlyList<string> Technologies,
    IReadOnlyList<ProjectDocumentSummary> Documents,
    IReadOnlyList<ProjectUpdateSummary> RecentUpdates,
    IReadOnlyList<ProjectMilestoneSummary> Milestones,
    IReadOnlyList<ProjectDecisionSummary> Decisions,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string ETag,
    Guid? IconAttachmentId = null);

public sealed record LinkProjectDocumentRequest(Guid PageId, string Role);

public sealed record CreateProjectUpdateRequest(
    string Category,
    string Title,
    string SummaryMarkdown,
    string VerificationStatus,
    string? OccurredAt,
    string? CommitSha,
    string? ReleaseTag,
    string? IssueIdentifier,
    string? Url,
    Guid? PageId,
    Guid? DecisionRecordId,
    Guid? MilestoneId,
    Guid? AttachmentReferenceId,
    Guid? SupersedesUpdateId);

public sealed record CreateProjectMilestoneRequest(string Name, string? TargetDate, string Summary, string SuccessCriteria);

public sealed record UpdateProjectMilestoneRequest(string Name, string? TargetDate, string Summary, string SuccessCriteria, string State);

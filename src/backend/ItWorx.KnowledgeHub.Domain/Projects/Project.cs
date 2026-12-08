using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Domain.Projects;

/// <summary>
/// A structured aggregate linked to pages, decisions, runbooks, updates and
/// milestones — not a duplicate folder of content (docs/15-project-hub.md).
/// </summary>
public sealed class Project
{
    public const int MaxTechnologyCount = 25;
    public const int MaxTechnologyLength = 64;

    private Project(
        Guid id,
        Guid workspaceId,
        string name,
        string slug,
        string summary,
        ProjectLifecycleStatus status,
        ProjectPriority priority,
        string currentStateMarkdown,
        Guid ownerId,
        DateOnly? startDate,
        DateOnly? targetDate,
        DateOnly? completionDate,
        string? repositoryUrl,
        string? liveUrl,
        string? documentationUrl,
        string? issueTrackerUrl,
        Guid createdBy,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        WorkspaceId = workspaceId;
        Name = name;
        Slug = slug;
        Summary = summary;
        Status = status;
        Priority = priority;
        CurrentStateMarkdown = currentStateMarkdown;
        OwnerId = ownerId;
        StartDate = startDate;
        TargetDate = targetDate;
        CompletionDate = completionDate;
        RepositoryUrl = repositoryUrl;
        LiveUrl = liveUrl;
        DocumentationUrl = documentationUrl;
        IssueTrackerUrl = issueTrackerUrl;
        // Not a constructor parameter: EF Core's constructor-binding materialization
        // only binds parameters whose name matches a mapped property, and this array
        // property is deliberately named TechnologiesValue (not "technologies") to
        // keep the read-only wrapper Technologies distinct — same pattern as
        // Page.TagsValue (see EF ctor param-name binding note in agent memory).
        TechnologiesValue = [];
        CreatedBy = createdBy;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; }

    public Guid WorkspaceId { get; }

    public string Name { get; private set; }

    public string Slug { get; private set; }

    public string Summary { get; private set; }

    public ProjectLifecycleStatus Status { get; private set; }

    public ProjectPriority Priority { get; private set; }

    public string CurrentStateMarkdown { get; private set; }

    public Guid OwnerId { get; private set; }

    public DateOnly? StartDate { get; private set; }

    public DateOnly? TargetDate { get; private set; }

    public DateOnly? CompletionDate { get; private set; }

    public string? RepositoryUrl { get; private set; }

    public string? LiveUrl { get; private set; }

    public string? DocumentationUrl { get; private set; }

    public string? IssueTrackerUrl { get; private set; }

    /// <summary>The latest uploaded project icon attachment, if one was supplied.</summary>
    public Guid? IconAttachmentReferenceId { get; private set; }

    /// <summary>Persisted, mapped technology list — same normalized-array pattern as
    /// <c>Page.TagsValue</c> (ADR-012 decision 4, reused per ADR-014).</summary>
    public string[] TechnologiesValue { get; private set; }

    public IReadOnlyList<string> Technologies => TechnologiesValue;

    public Guid CreatedBy { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsArchived => Status == ProjectLifecycleStatus.Archived;

    public static Project Create(
        Guid workspaceId,
        string name,
        string summary,
        ProjectPriority priority,
        string currentStateMarkdown,
        Guid ownerId,
        Guid createdBy,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return new Project(
            Guid.NewGuid(),
            workspaceId,
            name.Trim(),
            PageSlug.FromTitle(name).Value,
            summary?.Trim() ?? string.Empty,
            ProjectLifecycleStatus.Concept,
            priority,
            currentStateMarkdown ?? string.Empty,
            ownerId,
            startDate: null,
            targetDate: null,
            completionDate: null,
            repositoryUrl: null,
            liveUrl: null,
            documentationUrl: null,
            issueTrackerUrl: null,
            createdBy,
            now,
            now);
    }

    /// <summary>Every direct transition this state diagram allows
    /// (docs/15-project-hub.md). <c>Archived</c> is deliberately terminal in v1 — see
    /// docs/adr/ADR-014-m5-project-hub-adrs-runbooks.md.</summary>
    private static readonly Dictionary<ProjectLifecycleStatus, ProjectLifecycleStatus[]> AllowedTransitions = new()
    {
        [ProjectLifecycleStatus.Concept] = [ProjectLifecycleStatus.Planned, ProjectLifecycleStatus.Paused, ProjectLifecycleStatus.Archived],
        [ProjectLifecycleStatus.Planned] = [ProjectLifecycleStatus.Active, ProjectLifecycleStatus.Paused, ProjectLifecycleStatus.Archived],
        [ProjectLifecycleStatus.Active] = [
            ProjectLifecycleStatus.Blocked, ProjectLifecycleStatus.Maintenance, ProjectLifecycleStatus.Completed,
            ProjectLifecycleStatus.Paused, ProjectLifecycleStatus.Archived
        ],
        [ProjectLifecycleStatus.Blocked] = [ProjectLifecycleStatus.Active, ProjectLifecycleStatus.Paused, ProjectLifecycleStatus.Archived],
        [ProjectLifecycleStatus.Maintenance] = [
            ProjectLifecycleStatus.Active, ProjectLifecycleStatus.Completed, ProjectLifecycleStatus.Paused, ProjectLifecycleStatus.Archived
        ],
        [ProjectLifecycleStatus.Completed] = [ProjectLifecycleStatus.Paused, ProjectLifecycleStatus.Archived],
        [ProjectLifecycleStatus.Paused] = [
            ProjectLifecycleStatus.Concept, ProjectLifecycleStatus.Planned, ProjectLifecycleStatus.Active,
            ProjectLifecycleStatus.Blocked, ProjectLifecycleStatus.Maintenance, ProjectLifecycleStatus.Archived
        ],
        [ProjectLifecycleStatus.Archived] = []
    };

    public static bool CanTransition(ProjectLifecycleStatus from, ProjectLifecycleStatus to) =>
        from == to || (AllowedTransitions.TryGetValue(from, out var allowed) && allowed.Contains(to));

    public void ChangeStatus(ProjectLifecycleStatus newStatus, Guid updatedBy, DateTimeOffset now)
    {
        if (!CanTransition(Status, newStatus))
        {
            throw new InvalidOperationException($"Cannot transition a project from {Status} to {newStatus}.");
        }

        Status = newStatus;
        UpdatedAt = now;
        _ = updatedBy;
    }

    public void UpdateDetails(
        string name,
        string summary,
        ProjectPriority priority,
        string currentStateMarkdown,
        Guid ownerId,
        DateOnly? startDate,
        DateOnly? targetDate,
        DateOnly? completionDate,
        string? repositoryUrl,
        string? liveUrl,
        string? documentationUrl,
        string? issueTrackerUrl,
        Guid updatedBy,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Name = name.Trim();
        Slug = PageSlug.FromTitle(name).Value;
        Summary = summary?.Trim() ?? string.Empty;
        Priority = priority;
        CurrentStateMarkdown = currentStateMarkdown ?? string.Empty;
        OwnerId = ownerId;
        StartDate = startDate;
        TargetDate = targetDate;
        CompletionDate = completionDate;
        RepositoryUrl = string.IsNullOrWhiteSpace(repositoryUrl) ? null : repositoryUrl.Trim();
        LiveUrl = string.IsNullOrWhiteSpace(liveUrl) ? null : liveUrl.Trim();
        DocumentationUrl = string.IsNullOrWhiteSpace(documentationUrl) ? null : documentationUrl.Trim();
        IssueTrackerUrl = string.IsNullOrWhiteSpace(issueTrackerUrl) ? null : issueTrackerUrl.Trim();
        UpdatedAt = now;
        _ = updatedBy;
    }

    /// <summary>Normalizes and replaces the technology list — same bounded,
    /// case-insensitive-dedup pattern as <c>Page.ReplaceTags</c> (ADR-012 decision 4),
    /// reused here rather than the full <c>TechnologyTag</c>/join-table model
    /// (ADR-014).</summary>
    public void ReplaceTechnologies(IEnumerable<string> technologies)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var normalized = new List<string>();

        foreach (var raw in technologies)
        {
            var trimmed = raw.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (trimmed.Length > MaxTechnologyLength)
            {
                trimmed = trimmed[..MaxTechnologyLength];
            }

            if (seen.Add(trimmed) && normalized.Count < MaxTechnologyCount)
            {
                normalized.Add(trimmed);
            }
        }

        TechnologiesValue = [.. normalized];
    }

    public void SetIconAttachment(Guid? attachmentReferenceId, DateTimeOffset now)
    {
        IconAttachmentReferenceId = attachmentReferenceId;
        UpdatedAt = now;
    }
}

using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Domain.Projects;

/// <summary>A project-specific milestone, distinct from repository build milestones
/// (docs/15-project-hub.md — "They do not reuse repository build milestone IDs.").
/// </summary>
public sealed class ProjectMilestone
{
    private ProjectMilestone(
        Guid id,
        Guid projectId,
        string name,
        string sortKeyValue,
        ProjectMilestoneState state,
        DateOnly? targetDate,
        DateOnly? completionDate,
        string summary,
        string successCriteria,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        ProjectId = projectId;
        Name = name;
        SortKeyValue = sortKeyValue;
        State = state;
        TargetDate = targetDate;
        CompletionDate = completionDate;
        Summary = summary;
        SuccessCriteria = successCriteria;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; }

    public Guid ProjectId { get; }

    public string Name { get; private set; }

    public string SortKeyValue { get; private set; }

    public SortKey SortKey => Knowledge.SortKey.Parse(SortKeyValue);

    public ProjectMilestoneState State { get; private set; }

    public DateOnly? TargetDate { get; private set; }

    public DateOnly? CompletionDate { get; private set; }

    public string Summary { get; private set; }

    public string SuccessCriteria { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static ProjectMilestone Create(
        Guid projectId,
        string name,
        SortKey sortKey,
        DateOnly? targetDate,
        string summary,
        string successCriteria,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return new ProjectMilestone(
            Guid.NewGuid(),
            projectId,
            name.Trim(),
            sortKey.Value,
            ProjectMilestoneState.Planned,
            targetDate,
            completionDate: null,
            summary?.Trim() ?? string.Empty,
            successCriteria?.Trim() ?? string.Empty,
            now,
            now);
    }

    public void UpdateDetails(string name, DateOnly? targetDate, string summary, string successCriteria, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Name = name.Trim();
        TargetDate = targetDate;
        Summary = summary?.Trim() ?? string.Empty;
        SuccessCriteria = successCriteria?.Trim() ?? string.Empty;
        UpdatedAt = now;
    }

    public void ChangeState(ProjectMilestoneState newState, DateTimeOffset now)
    {
        State = newState;
        CompletionDate = newState == ProjectMilestoneState.Completed
            ? DateOnly.FromDateTime(now.UtcDateTime)
            : CompletionDate;
        UpdatedAt = now;
    }
}

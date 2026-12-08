namespace ItWorx.KnowledgeHub.Domain.Projects;

/// <summary>docs/15-project-hub.md lifecycle diagram.</summary>
public enum ProjectLifecycleStatus
{
    Concept = 0,
    Planned = 1,
    Active = 2,
    Blocked = 3,
    Maintenance = 4,
    Paused = 5,
    Completed = 6,
    Archived = 7
}

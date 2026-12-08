namespace ItWorx.KnowledgeHub.Domain.Migration;

public enum ImportJobStatus
{
    Discovered = 0,
    PlanReady = 1,
    Executing = 2,
    Completed = 3,
    Failed = 4,
    RolledBack = 5
}

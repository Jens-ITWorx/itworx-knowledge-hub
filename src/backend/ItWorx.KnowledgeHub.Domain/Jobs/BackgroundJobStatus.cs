namespace ItWorx.KnowledgeHub.Domain.Jobs;

public enum BackgroundJobStatus
{
    Queued,
    Running,
    Succeeded,
    PartiallySucceeded,
    Failed,
    Cancelled
}

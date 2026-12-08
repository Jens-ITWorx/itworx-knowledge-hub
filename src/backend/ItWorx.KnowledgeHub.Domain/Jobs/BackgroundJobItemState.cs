namespace ItWorx.KnowledgeHub.Domain.Jobs;

public enum BackgroundJobItemState
{
    Pending,
    Processing,
    Succeeded,
    Skipped,
    Failed
}

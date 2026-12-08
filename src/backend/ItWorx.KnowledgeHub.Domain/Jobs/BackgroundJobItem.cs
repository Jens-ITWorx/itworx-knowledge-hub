namespace ItWorx.KnowledgeHub.Domain.Jobs;

/// <summary>One row in the database-side snapshot of a course-tagging job. The stable
/// ordinal lets workers resume after a process restart without loading a subtree into
/// application memory.</summary>
public sealed class BackgroundJobItem
{
    private BackgroundJobItem() { }

    public long Ordinal { get; private set; }
    public Guid JobId { get; private set; }
    public Guid PageId { get; private set; }
    public bool InitiallyTagged { get; private set; }
    public BackgroundJobItemState State { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    public void MarkProcessing(DateTimeOffset now)
    {
        if (State is BackgroundJobItemState.Pending or BackgroundJobItemState.Processing)
        {
            State = BackgroundJobItemState.Processing;
            StartedAt ??= now;
        }
    }

    public void Complete(BackgroundJobItemState state, DateTimeOffset now)
    {
        if (state is not (BackgroundJobItemState.Succeeded or BackgroundJobItemState.Skipped or BackgroundJobItemState.Failed))
            throw new ArgumentOutOfRangeException(nameof(state));
        State = state;
        CompletedAt = now;
    }
}

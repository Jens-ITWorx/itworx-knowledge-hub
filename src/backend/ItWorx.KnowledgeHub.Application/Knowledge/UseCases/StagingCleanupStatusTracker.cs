namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record StagingCleanupStatusSnapshot(
    bool RunInProgress,
    DateTimeOffset? LastRunStartedAt,
    DateTimeOffset? LastRunCompletedAt,
    StagingCleanupRunResult? LastResult,
    string? LastRunTrigger);

/// <summary>
/// In-process record of the most recent cleanup run, surfaced by the admin status
/// endpoint (docs/adr/ADR-029-v2-r5-final-hardening.md — "beheerinformatie"). Registered
/// as a singleton: intentionally in-memory only, not persisted — a restart losing the
/// "last run" display is an acceptable, explicitly documented limitation (the actual
/// cleanup guarantee itself does not depend on this tracker at all; it only reflects
/// history for operators).
/// </summary>
public sealed class StagingCleanupStatusTracker
{
    private readonly object gate = new();
    private bool runInProgress;
    private DateTimeOffset? lastRunStartedAt;
    private DateTimeOffset? lastRunCompletedAt;
    private StagingCleanupRunResult? lastResult;
    private string? lastRunTrigger;

    public void RecordStart(DateTimeOffset startedAt, string trigger)
    {
        lock (gate)
        {
            runInProgress = true;
            lastRunStartedAt = startedAt;
            lastRunTrigger = trigger;
        }
    }

    public void RecordCompletion(DateTimeOffset completedAt, StagingCleanupRunResult result)
    {
        lock (gate)
        {
            runInProgress = false;
            lastRunCompletedAt = completedAt;
            lastResult = result;
        }
    }

    public StagingCleanupStatusSnapshot GetSnapshot()
    {
        lock (gate)
        {
            return new StagingCleanupStatusSnapshot(runInProgress, lastRunStartedAt, lastRunCompletedAt, lastResult, lastRunTrigger);
        }
    }
}

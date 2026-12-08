namespace ItWorx.KnowledgeHub.Contracts.Admin;

public sealed record StagingCleanupStatusResponse(
    int ActiveSessionCount,
    int ExpiredPendingCleanupCount,
    bool RunInProgress,
    DateTimeOffset? LastRunStartedAt,
    DateTimeOffset? LastRunCompletedAt,
    string? LastRunTrigger,
    StagingCleanupRunSummary? LastResult);

public sealed record StagingCleanupRunSummary(
    int SessionsExpired,
    int SessionsClaimed,
    int SessionsLostRace,
    int AttachmentReferencesRemoved,
    int BlobsRemoved,
    IReadOnlyList<string> Warnings);

public sealed record RunStagingCleanupRequest(bool DryRun);

public sealed record RunStagingCleanupResponse(bool DryRun, StagingCleanupRunSummary Result);

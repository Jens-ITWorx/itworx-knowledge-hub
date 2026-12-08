namespace ItWorx.KnowledgeHub.Contracts.Operations;

/// <summary>Never includes a filesystem path, connection string or any other private
/// detail — only what an administrator needs to judge backup health
/// when returned in an API response.</summary>
public sealed record BackupSummaryResponse(
    string BackupId,
    DateTimeOffset CreatedAt,
    long TotalSizeBytes,
    int TableCount,
    long TotalRowCount,
    int AttachmentCount,
    string SchemaVersion,
    string ProductVersion,
    bool Protected = false,
    string ProtectionETag = "0",
    DateTimeOffset? IntegrityVerifiedAt = null,
    DateTimeOffset? RestoreVerifiedAt = null,
    bool? LastRestoreSucceeded = null);

public sealed record BackupListResponse(IReadOnlyList<BackupSummaryResponse> Items);

public sealed record BackupProtectionRequest(bool Protected);

public sealed record BackupStatusResponse(
    string State,
    string ScheduleAuthority,
    string ScheduleDescription,
    DateTimeOffset? NextScheduledRun,
    DateTimeOffset? NextExpectedBy,
    DateTimeOffset? LastSuccessfulBackupAt,
    DateTimeOffset? LastIntegrityVerifiedAt,
    DateTimeOffset? LastVerifiedRestoreAt,
    string RestoreConfidence,
    long StoredBackupBytes,
    int ProtectedCount,
    int ExpectedIntervalHours,
    int ApplicationRetentionCount,
    int DailyRetentionExpectation,
    int WeeklyRetentionExpectation,
    int MonthlyRetentionExpectation,
    int RestoreVerificationMaxAgeDays,
    string SchedulerState = "Disabled",
    string? SchedulerMessage = null,
    string? CurrentIntervalJobStatus = null,
    DateTimeOffset? LastFailedBackupAt = null);

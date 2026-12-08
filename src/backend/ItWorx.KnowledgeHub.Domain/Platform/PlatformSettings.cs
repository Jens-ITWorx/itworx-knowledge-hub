namespace ItWorx.KnowledgeHub.Domain.Platform;

public sealed record IngestionProposalPolicyValues(
    bool Enabled,
    int MaximumSourceCount,
    long MaximumSourceBytes,
    int FailedRetryLimit);

/// <summary>
/// Expectations about operator-managed backup jobs. The application records and reports
/// these values; it does not schedule or prune external backup jobs.
/// </summary>
public sealed record BackupPolicyExpectationValues(
    int ExpectedIntervalHours,
    string ScheduleDescription,
    int DailyRetentionCount,
    int WeeklyRetentionCount,
    int MonthlyRetentionCount,
    int ProtectedBackupCount,
    int RestoreVerificationMaxAgeDays);

public sealed record InventoryFreshnessPolicyValues(int WarningAfterHours);

public sealed record PlatformSettingsValues(
    string DisplayName,
    string PrimaryLocale,
    string TimeZone,
    IngestionProposalPolicyValues IngestionProposals,
    BackupPolicyExpectationValues BackupPolicyExpectation,
    InventoryFreshnessPolicyValues InventoryFreshnessPolicy);

/// <summary>Versioned, installation-wide operator policy.</summary>
public sealed class PlatformSettings
{
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000002");

    private PlatformSettings() { }

    private PlatformSettings(PlatformSettingsValues values, DateTimeOffset now)
    {
        Id = SingletonId;
        Apply(values);
        Version = 1;
        UpdatedAt = now;
    }

    public Guid Id { get; private set; }

    public string DisplayName { get; private set; } = "ItWorx Knowledge Hub";

    public string PrimaryLocale { get; private set; } = "nl-BE";

    public string TimeZone { get; private set; } = "Europe/Brussels";

    public bool IngestionEnabled { get; private set; }

    public int MaximumSourceCount { get; private set; } = 20;

    public long MaximumSourceBytes { get; private set; } = 104_857_600;

    public int FailedRetryLimit { get; private set; } = 3;

    public int BackupExpectedIntervalHours { get; private set; } = 24;

    public string BackupScheduleDescription { get; private set; } = "Extern beheerd";

    public int BackupDailyRetentionCount { get; private set; } = 7;

    public int BackupWeeklyRetentionCount { get; private set; } = 4;

    public int BackupMonthlyRetentionCount { get; private set; } = 6;

    public int ProtectedBackupCount { get; private set; } = 1;

    public int RestoreVerificationMaxAgeDays { get; private set; } = 90;

    public int InventoryWarningAfterHours { get; private set; } = 24;

    /// <summary>Monotonic strong ETag for this row.</summary>
    public int Version { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static PlatformSettings Create(PlatformSettingsValues values, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(values);
        return new PlatformSettings(values, now);
    }

    public PlatformSettingsValues ToValues() => new(
        DisplayName,
        PrimaryLocale,
        TimeZone,
        new IngestionProposalPolicyValues(IngestionEnabled, MaximumSourceCount, MaximumSourceBytes, FailedRetryLimit),
        new BackupPolicyExpectationValues(
            BackupExpectedIntervalHours, BackupScheduleDescription, BackupDailyRetentionCount, BackupWeeklyRetentionCount,
            BackupMonthlyRetentionCount, ProtectedBackupCount, RestoreVerificationMaxAgeDays),
        new InventoryFreshnessPolicyValues(InventoryWarningAfterHours));

    public void Replace(PlatformSettingsValues values, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(values);
        Apply(values);
        Version = checked(Version + 1);
        UpdatedAt = now;
    }

    private void Apply(PlatformSettingsValues values)
    {
        DisplayName = values.DisplayName;
        PrimaryLocale = values.PrimaryLocale;
        TimeZone = values.TimeZone;
        IngestionEnabled = values.IngestionProposals.Enabled;
        MaximumSourceCount = values.IngestionProposals.MaximumSourceCount;
        MaximumSourceBytes = values.IngestionProposals.MaximumSourceBytes;
        FailedRetryLimit = values.IngestionProposals.FailedRetryLimit;
        BackupExpectedIntervalHours = values.BackupPolicyExpectation.ExpectedIntervalHours;
        BackupScheduleDescription = values.BackupPolicyExpectation.ScheduleDescription;
        BackupDailyRetentionCount = values.BackupPolicyExpectation.DailyRetentionCount;
        BackupWeeklyRetentionCount = values.BackupPolicyExpectation.WeeklyRetentionCount;
        BackupMonthlyRetentionCount = values.BackupPolicyExpectation.MonthlyRetentionCount;
        ProtectedBackupCount = values.BackupPolicyExpectation.ProtectedBackupCount;
        RestoreVerificationMaxAgeDays = values.BackupPolicyExpectation.RestoreVerificationMaxAgeDays;
        InventoryWarningAfterHours = values.InventoryFreshnessPolicy.WarningAfterHours;
    }
}

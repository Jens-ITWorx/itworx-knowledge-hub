namespace ItWorx.KnowledgeHub.Application.Operations;

/// <summary>Where a restore writes to — always a separate, empty target, never the
/// live production database/attachment store (docs/18-backup-restore.md: "Never test
/// restore by overwriting the only production instance").</summary>
public sealed record RestoreTarget(string ConnectionString, string AttachmentsDirectory);

public sealed record RestoreTableReport(string TableName, long RestoredRowCount, long ExpectedRowCount)
{
    public bool Matches => RestoredRowCount == ExpectedRowCount;
}

public sealed record RestoreReport(
    string BackupId,
    bool Success,
    IReadOnlyList<RestoreTableReport> Tables,
    int AttachmentsRestored,
    int AttachmentsExpected,
    IReadOnlyList<string> Warnings,
    string? ManifestSha256 = null)
{
    public bool AttachmentsMatch => AttachmentsRestored == AttachmentsExpected;
}

/// <summary>
/// Restores a backup into a clean target (docs/18-backup-restore.md "Restore
/// workflow"). Deliberately not reachable through the live production application's
/// normal request pipeline: restore runs the same deployable image in a distinct
/// maintenance/restore mode (see <c>RestoreModeRunner</c> in the API project and
/// ADR-016), never as an HTTP endpoint on the running app.
/// </summary>
public interface IRestoreService
{
    Task<RestoreReport> RestoreAsync(string backupId, RestoreTarget target, CancellationToken cancellationToken);
}

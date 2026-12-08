namespace ItWorx.KnowledgeHub.Application.Operations;

/// <summary>
/// Produces and lists full backups (docs/18-backup-restore.md). A backup captures
/// every base table via a schema-agnostic raw binary <c>COPY</c> and every
/// content-addressed attachment blob, verifies every file's hash before publishing,
/// and is never partially visible: it is assembled under a temporary name and only
/// renamed to its final, listable name once fully written and verified ("a failed
/// backup never replaces the last known-good backup").
/// </summary>
public interface IBackupService
{
    Task<BackupSummary> CreateBackupAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<BackupSummary>> ListBackupsAsync(CancellationToken cancellationToken);

    Task<BackupManifest?> GetManifestAsync(string backupId, CancellationToken cancellationToken);
}

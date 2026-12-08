namespace ItWorx.KnowledgeHub.Application.Operations;

public sealed record BackupEvidence(
    bool Protected,
    int ProtectionVersion,
    DateTimeOffset? IntegrityVerifiedAt,
    DateTimeOffset? RestoreVerifiedAt,
    bool? LastRestoreSucceeded);

public enum BackupProtectionResult { Updated, NotFound, Conflict }

/// <summary>Recovery evidence lives beside the backup, independently of the source database.</summary>
public interface IBackupEvidenceStore
{
    Task<BackupEvidence?> GetAsync(
        string backupId, CancellationToken cancellationToken, string? expectedManifestSha256 = null);
    Task RecordRestoreAsync(string backupId, RestoreReport report, CancellationToken cancellationToken);
    Task<BackupProtectionResult> SetProtectionAsync(
        string backupId, bool protect, int expectedVersion, Guid actorId, CancellationToken cancellationToken);
}

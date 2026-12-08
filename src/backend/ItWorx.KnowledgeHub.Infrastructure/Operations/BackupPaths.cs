namespace ItWorx.KnowledgeHub.Infrastructure.Operations;

/// <summary>Resolved filesystem roots the backup/restore services read and write —
/// kept as one small DI-registered value rather than each service re-reading
/// configuration independently.</summary>
public sealed record BackupPaths(string BackupsRoot, string AttachmentsRoot, string KeysRoot)
{
    /// <summary>Authentication key for backup integrity receipts. This file must
    /// remain outside <see cref="BackupsRoot"/> so a backup-directory write access
    /// cannot be used to forge its own authenticity evidence.</summary>
    public string IntegrityKeyPath => Path.Combine(KeysRoot, "backup-integrity.key");
}

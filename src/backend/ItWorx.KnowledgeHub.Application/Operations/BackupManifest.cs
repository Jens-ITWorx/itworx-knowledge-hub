namespace ItWorx.KnowledgeHub.Application.Operations;

/// <summary>One database table captured by a backup, as a schema-agnostic raw binary
/// COPY blob (docs/18-backup-restore.md "PostgreSQL logical dump in a supported
/// restorable format" — see ADR-016 for why raw binary <c>COPY</c> was chosen over
/// shelling out to the <c>pg_dump</c> CLI).</summary>
public sealed record BackupTableManifestEntry(string TableName, string FileName, long RowCount, long SizeBytes, string Sha256);

/// <summary>One content-addressed attachment blob included in a backup.</summary>
public sealed record BackupAttachmentManifestEntry(string Sha256, string RelativePath, long SizeBytes);

/// <summary>The self-describing record of exactly what a backup contains
/// (docs/18-backup-restore.md "Backup contents"). Written to
/// <c>&lt;backup-directory&gt;/manifest.json</c> and is itself the source of truth for
/// listing/retention — there is deliberately no separate database-backed backup
/// registry, since a backup must remain discoverable even if the database that
/// produced it is later lost.</summary>
public sealed record BackupManifest(
    string BackupId,
    DateTimeOffset CreatedAt,
    string Product,
    string ProductVersion,
    string Commit,
    string SchemaVersion,
    IReadOnlyList<BackupTableManifestEntry> Tables,
    IReadOnlyList<BackupAttachmentManifestEntry> Attachments,
    long TotalSizeBytes)
{
    public long TotalRowCount => Tables.Sum(table => table.RowCount);
}

/// <summary>A compact, listable summary of a completed backup — never includes
/// secrets, connection strings or private filesystem paths (CLAUDE.md API rules).</summary>
public sealed record BackupSummary(
    string BackupId,
    DateTimeOffset CreatedAt,
    long TotalSizeBytes,
    int TableCount,
    long TotalRowCount,
    int AttachmentCount,
    string SchemaVersion,
    string ProductVersion);

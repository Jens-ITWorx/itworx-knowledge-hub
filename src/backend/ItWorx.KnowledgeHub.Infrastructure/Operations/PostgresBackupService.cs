using System.Security.Cryptography;
using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Operations;
using ItWorx.KnowledgeHub.Infrastructure.Identity;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Npgsql;

namespace ItWorx.KnowledgeHub.Infrastructure.Operations;

/// <summary>
/// Full backup implementation (docs/18-backup-restore.md). Every base table is
/// captured via <see cref="NpgsqlConnection.BeginRawBinaryCopyAsync"/> — a
/// schema-agnostic, opaque binary export/import mechanism Npgsql itself documents as
/// intended "for exporting a table as an opaque blob, for the purpose of importing it
/// back later" — rather than shelling out to the external <c>pg_dump</c> CLI (see
/// ADR-016 decision 1). This keeps backup/restore fully native to the already-used
/// Npgsql driver, requires no extra binary in the production image, and is directly
/// testable on any machine with Docker/Testcontainers, without a locally installed
/// PostgreSQL client toolchain.
/// </summary>
public sealed class PostgresBackupService(
    DatabaseConnectionOptions connectionOptions,
    BackupPaths paths,
    InstallationDefaults installationDefaults,
    TimeProvider timeProvider,
    int retainedBackupCount = 14) : IBackupService
{
    private const string TempPrefix = ".tmp-";
    private static readonly JsonSerializerOptions ManifestSerializerOptions = new() { WriteIndented = true };

    public async Task<BackupSummary> CreateBackupAsync(CancellationToken cancellationToken)
    {
        BackupStorageSafety.EnsurePrivateDirectory(paths.BackupsRoot);
        await using var lease = await AcquireLeaseAsync(cancellationToken);

        var backupId = $"{timeProvider.GetUtcNow():yyyyMMddTHHmmssZ}-{Guid.NewGuid().ToString("N")[..8]}";
        var tempDir = Path.Combine(paths.BackupsRoot, TempPrefix + backupId);
        var dbDir = Path.Combine(tempDir, "db");
        var attachmentsDir = Path.Combine(tempDir, "attachments");
        BackupStorageSafety.EnsurePrivateDirectory(tempDir);
        BackupStorageSafety.EnsurePrivateDirectory(dbDir);
        BackupStorageSafety.EnsurePrivateDirectory(attachmentsDir);

        try
        {
            var (schemaVersion, tableEntries) = await BackupTablesAsync(dbDir, cancellationToken);
            var attachmentEntries = await BackupAttachmentsAsync(attachmentsDir, cancellationToken);

            var manifest = new BackupManifest(
                backupId,
                timeProvider.GetUtcNow(),
                "ItWorx Knowledge Hub",
                installationDefaults.ProductVersion,
                Environment.GetEnvironmentVariable("Build__Commit") ?? "development",
                schemaVersion,
                tableEntries,
                attachmentEntries,
                tableEntries.Sum(t => t.SizeBytes) + attachmentEntries.Sum(a => a.SizeBytes));

            await VerifyFilesAsync(dbDir, tableEntries.Select(t => (t.FileName, t.Sha256)), cancellationToken);
            await VerifyFilesAsync(attachmentsDir, attachmentEntries.Select(a => (a.RelativePath, a.Sha256)), cancellationToken);

            var manifestPath = Path.Combine(tempDir, "manifest.json");
            await using (var manifestStream = BackupStorageSafety.CreatePrivateFile(
                manifestPath, options: FileOptions.Asynchronous))
            {
                await JsonSerializer.SerializeAsync(
                    manifestStream, manifest, ManifestSerializerOptions, cancellationToken);
            }
            await FileBackupEvidenceStore.WriteIntegrityAsync(tempDir, backupId, paths, timeProvider.GetUtcNow(), cancellationToken);

            var finalDir = Path.Combine(paths.BackupsRoot, backupId);
            // Same-volume directory rename: the backup only becomes visible to
            // ListBackupsAsync at this single atomic step, never mid-write
            // (docs/18-backup-restore.md "atomically publish completed backup").
            Directory.Move(tempDir, finalDir);

            await ApplyRetentionAsync(cancellationToken);

            return new BackupSummary(
                backupId,
                manifest.CreatedAt,
                manifest.TotalSizeBytes,
                tableEntries.Count,
                manifest.TotalRowCount,
                attachmentEntries.Count,
                manifest.SchemaVersion,
                manifest.ProductVersion);
        }
        catch
        {
            // A failed backup never replaces the last known-good backup — the
            // partially written attempt is cleaned up, never published under its
            // final, listable name.
            TryDeleteDirectory(tempDir);
            throw;
        }
    }

    public Task<IReadOnlyList<BackupSummary>> ListBackupsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<BackupSummary>>(
            EnumerateCompletedBackupDirectories()
                .Select(ReadManifest)
                .Where(manifest => manifest is not null)
                .Select(manifest => new BackupSummary(
                    manifest!.BackupId,
                    manifest.CreatedAt,
                    manifest.TotalSizeBytes,
                    manifest.Tables.Count,
                    manifest.TotalRowCount,
                    manifest.Attachments.Count,
                    manifest.SchemaVersion,
                    manifest.ProductVersion))
                .OrderByDescending(summary => summary.CreatedAt)
                .ToList());

    public Task<BackupManifest?> GetManifestAsync(string backupId, CancellationToken cancellationToken)
    {
        if (!IsSafeBackupId(backupId))
        {
            return Task.FromResult<BackupManifest?>(null);
        }

        return Task.FromResult(ReadManifest(Path.Combine(paths.BackupsRoot, backupId)));
    }

    // --- table export ------------------------------------------------------------------

    private async Task<(string SchemaVersion, IReadOnlyList<BackupTableManifestEntry> Tables)> BackupTablesAsync(
        string dbDir, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionOptions.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        // COPY and row counts for every table share one PostgreSQL snapshot.
        await using var transaction = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken);

        var tables = await TableDiscovery.DiscoverBaseTablesAsync(connection, cancellationToken);
        const string schemaVersionSql = """
            SELECT migration_id
            FROM "public"."__EFMigrationsHistory"
            ORDER BY migration_id DESC
            LIMIT 1
            """;
        await using var schemaVersionCommand = new NpgsqlCommand(schemaVersionSql, connection, transaction);
        var schemaVersion = (string?)await schemaVersionCommand.ExecuteScalarAsync(cancellationToken)
            ?? throw new InvalidOperationException("Er is geen toegepaste databaseschemamigratie gevonden; de back-up is geweigerd.");
        var entries = new List<BackupTableManifestEntry>(tables.Count);

        foreach (var table in tables)
        {
            // Keep the SQL boundary defensive even though discovery validates catalog
            // identifiers before returning them.
            PostgresIdentifierSafety.RequireSafe(table);
            var fileName = $"{table}.bin";
            var filePath = Path.Combine(dbDir, fileName);

            await using (var rawCopy = await connection.BeginRawBinaryCopyAsync(
                $"COPY \"public\".\"{table}\" TO STDOUT (FORMAT BINARY)", cancellationToken))
            await using (var destination = BackupStorageSafety.CreatePrivateFile(
                filePath, options: FileOptions.Asynchronous))
            {
                await rawCopy.CopyToAsync(destination, cancellationToken);
            }

            var (sizeBytes, sha256) = await ComputeFileHashAsync(filePath, cancellationToken);

            await using var countCommand = new NpgsqlCommand($"SELECT count(*) FROM \"public\".\"{table}\"", connection, transaction);
            var rowCount = (long)(await countCommand.ExecuteScalarAsync(cancellationToken) ?? 0L);

            entries.Add(new BackupTableManifestEntry(table, fileName, rowCount, sizeBytes, sha256));
        }

        await transaction.CommitAsync(cancellationToken);
        return (schemaVersion, entries);
    }

    // --- attachment export ---------------------------------------------------------------

    private async Task<IReadOnlyList<BackupAttachmentManifestEntry>> BackupAttachmentsAsync(
        string attachmentsDir, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(paths.AttachmentsRoot))
        {
            return [];
        }

        var entries = new List<BackupAttachmentManifestEntry>();

        foreach (var sourcePath in Directory.EnumerateFiles(paths.AttachmentsRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(paths.AttachmentsRoot, sourcePath).Replace('\\', '/');
            // Never back up the write-side quarantine staging area — those files are
            // not yet committed content-addressed blobs and are not stable references
            // anything in the database points to.
            if (relative.StartsWith("_quarantine/", StringComparison.Ordinal))
            {
                continue;
            }

            if (!BackupStorageSafety.IsSafePath(paths.AttachmentsRoot, sourcePath))
                throw new InvalidOperationException("Onveilige bronopslag voor bijlagen.");

            var destinationPath = Path.Combine(attachmentsDir, relative);
            BackupStorageSafety.EnsurePrivateDirectory(Path.GetDirectoryName(destinationPath)!);
            await using (var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            await using (var destination = BackupStorageSafety.CreatePrivateFile(
                destinationPath, options: FileOptions.Asynchronous))
            {
                await source.CopyToAsync(destination, cancellationToken);
            }

            var (sizeBytes, sha256) = await ComputeFileHashAsync(destinationPath, cancellationToken);
            entries.Add(new BackupAttachmentManifestEntry(sha256, relative, sizeBytes));
        }

        return entries;
    }

    // --- verification --------------------------------------------------------------------

    private static async Task VerifyFilesAsync(
        string root,
        IEnumerable<(string RelativePath, string ExpectedSha256)> expected,
        CancellationToken cancellationToken)
    {
        foreach (var (relativePath, expectedSha256) in expected)
        {
            var path = Path.Combine(root, relativePath);
            var (_, actualSha256) = await ComputeFileHashAsync(path, cancellationToken);
            if (!string.Equals(actualSha256, expectedSha256, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Back-upverificatie mislukt voor bestand '{relativePath}': hash komt niet overeen.");
            }
        }
    }

    private static async Task<(long SizeBytes, string Sha256)> ComputeFileHashAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var sha256 = SHA256.Create();
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            sha256.TransformBlock(buffer, 0, read, null, 0);
            total += read;
        }

        sha256.TransformFinalBlock([], 0, 0);
        return (total, Convert.ToHexString(sha256.Hash!).ToLowerInvariant());
    }

    // --- retention ------------------------------------------------------------------------

    private async Task ApplyRetentionAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Deliberate v1 simplification of the daily/weekly/monthly tiered policy
        // docs/18-backup-restore.md describes: keep the newest N completed backups,
        // never fewer than one (ADR-016 decision 3).
        var completed = EnumerateCompletedBackupDirectories()
            .Select(dir => (Dir: dir, Manifest: ReadManifest(dir)))
            .Where(entry => entry.Manifest is not null)
            .OrderByDescending(entry => entry.Manifest!.CreatedAt)
            .ToList();

        foreach (var stale in completed.Skip(Math.Max(1, retainedBackupCount)))
        {
            var evidence = await new FileBackupEvidenceStore(paths, timeProvider).GetAsync(stale.Manifest!.BackupId, cancellationToken);
            if (evidence?.Protected != false) continue;
            TryDeleteDirectory(stale.Dir);
        }
    }

    // --- housekeeping ---------------------------------------------------------------------

    private IEnumerable<string> EnumerateCompletedBackupDirectories()
    {
        if (!Directory.Exists(paths.BackupsRoot))
        {
            yield break;
        }

        foreach (var dir in Directory.EnumerateDirectories(paths.BackupsRoot))
        {
            if (!BackupStorageSafety.IsSafePath(paths.BackupsRoot, dir)) continue;
            var name = Path.GetFileName(dir);
            if (name.StartsWith(TempPrefix, StringComparison.Ordinal) || name.StartsWith('.'))
            {
                continue;
            }

            if (File.Exists(Path.Combine(dir, "manifest.json")))
            {
                yield return dir;
            }
        }
    }

    private static BackupManifest? ReadManifest(string backupDirectory)
    {
        var manifestPath = Path.Combine(backupDirectory, "manifest.json");
        if (!BackupStorageSafety.IsSafePath(backupDirectory, manifestPath) || !File.Exists(manifestPath))
        {
            return null;
        }

        try
        {
            if (new FileInfo(manifestPath).Length > 16_777_216) return null;
            var manifest = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(manifestPath));
            if (manifest is null || manifest.BackupId != Path.GetFileName(backupDirectory)
                || manifest.Tables is null || manifest.Attachments is null)
                return null;

            try
            {
                PostgresIdentifierSafety.ValidateUniqueTableNames(manifest.Tables.Select(table => table?.TableName));
            }
            catch (InvalidOperationException)
            {
                return null;
            }

            if (manifest.Tables.Any(t => t is null || string.IsNullOrWhiteSpace(t.FileName)
                    || Path.GetFileName(t.FileName) != t.FileName
                    || !BackupStorageSafety.IsSafePath(backupDirectory, Path.Combine(backupDirectory, "db", t.FileName)))
                || manifest.Attachments.Any(a => a is null || string.IsNullOrWhiteSpace(a.RelativePath)
                    || Path.IsPathRooted(a.RelativePath)
                    || !BackupStorageSafety.IsSafePath(Path.Combine(backupDirectory, "attachments"),
                        Path.Combine(backupDirectory, "attachments", a.RelativePath)))) return null;
            return manifest;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsSafeBackupId(string backupId) =>
        backupId.Length > 0
        && backupId.Length <= 100
        && backupId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private void TryDeleteDirectory(string path)
    {
        try
        {
            if (BackupStorageSafety.IsSafePath(paths.BackupsRoot, path) && Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup; a leftover .tmp-* directory is swept on the next
            // backup attempt (see AcquireLeaseAsync's stale-lease note) rather than
            // risking throwing out of an already-failing operation's cleanup path.
        }
    }

    private Task<IAsyncDisposable> AcquireLeaseAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return Task.FromResult<IAsyncDisposable>(BackupStorageSafety.AcquireLease(paths.BackupsRoot));
        }
        catch (IOException exception)
        {
            throw new InvalidOperationException(
                "Er loopt al een back-up; wacht tot deze is afgerond voordat u een nieuwe start.", exception);
        }
    }

}

using System.Security.Cryptography;
using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Operations;
using Npgsql;

namespace ItWorx.KnowledgeHub.Infrastructure.Operations;

/// <summary>
/// Restores a backup into a clean target (docs/18-backup-restore.md "Restore
/// workflow"). Every table restore runs inside one transaction with triggers
/// (including FK enforcement triggers) disabled for the duration — the standard
/// technique for a schema-agnostic bulk logical restore without needing to compute a
/// foreign-key-safe table insertion order — and identity sequences are reset
/// afterwards so the next ordinary insert does not collide with a restored row
/// (ADR-016 decision 2).
/// </summary>
public sealed class PostgresRestoreService(BackupPaths paths, IBackupEvidenceStore evidence) : IRestoreService
{
    private const long MaximumManifestBytes = 16 * 1024 * 1024;
    private const string SnapshotDirectoryPrefix = ".ikh-restore-";

    public async Task<RestoreReport> RestoreAsync(string backupId, RestoreTarget target, CancellationToken cancellationToken)
    {
        if (!BackupStorageSafety.SafeId(backupId)) throw new InvalidOperationException("Ongeldig back-up-ID.");
        var targetAttachmentsDirectory = ValidateEmptyTargetAttachmentsDirectory(target.AttachmentsDirectory);
        await using var lease = BackupStorageSafety.AcquireLease(paths.BackupsRoot);
        var backupDirectory = Path.Combine(paths.BackupsRoot, backupId);
        var manifestPath = Path.Combine(backupDirectory, "manifest.json");
        if (!BackupStorageSafety.IsSafePath(paths.BackupsRoot, backupDirectory)
            || !BackupStorageSafety.IsSafePath(backupDirectory, manifestPath))
            throw new InvalidOperationException("Onveilige back-upopslag.");
        await ValidateManifestIdentifiersAsync(manifestPath, cancellationToken);
        await using var snapshot = await CreateVerifiedSnapshotAsync(
            backupId, backupDirectory, manifestPath, targetAttachmentsDirectory, cancellationToken);
        var manifest = snapshot.Manifest;

        var warnings = new List<string>();
        var tableReports = new List<RestoreTableReport>();

        await using (var connection = new NpgsqlConnection(target.ConnectionString))
        {
            await connection.OpenAsync(cancellationToken);
            await EnsureTargetSchemaMatchesAsync(connection, manifest.SchemaVersion, cancellationToken);
            await EnsureTargetIsCleanAsync(connection, cancellationToken);

            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

            foreach (var table in manifest.Tables)
            {
                await using (var disable = new NpgsqlCommand(
                    $"ALTER TABLE \"public\".\"{table.TableName}\" DISABLE TRIGGER ALL", connection, transaction))
                {
                    await disable.ExecuteNonQueryAsync(cancellationToken);
                }

                await using (var rawCopy = await connection.BeginRawBinaryCopyAsync(
                    $"COPY \"public\".\"{table.TableName}\" FROM STDIN (FORMAT BINARY)", cancellationToken))
                await using (var source = new FileStream(
                    SafeRelativePath(snapshot.DatabaseDirectory, table.FileName, flatOnly: true),
                    FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    await source.CopyToAsync(rawCopy, cancellationToken);
                }

                await using (var enable = new NpgsqlCommand(
                    $"ALTER TABLE \"public\".\"{table.TableName}\" ENABLE TRIGGER ALL", connection, transaction))
                {
                    await enable.ExecuteNonQueryAsync(cancellationToken);
                }

                await using var countCommand = new NpgsqlCommand(
                    $"SELECT count(*) FROM \"public\".\"{table.TableName}\"", connection, transaction);
                var restoredRowCount = (long)(await countCommand.ExecuteScalarAsync(cancellationToken) ?? 0L);
                tableReports.Add(new RestoreTableReport(table.TableName, restoredRowCount, table.RowCount));
            }

            await ResetIdentitySequencesAsync(connection, transaction, cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        var attachmentsRestored = await RestoreAttachmentsAsync(
            snapshot.AttachmentsDirectory, manifest, target.AttachmentsDirectory, cancellationToken);

        foreach (var mismatch in tableReports.Where(report => !report.Matches))
        {
            warnings.Add($"Tabel '{mismatch.TableName}': {mismatch.RestoredRowCount} rijen hersteld, {mismatch.ExpectedRowCount} verwacht.");
        }

        var success = tableReports.All(report => report.Matches) && attachmentsRestored == manifest.Attachments.Count;

        var report = new RestoreReport(
            backupId, success, tableReports, attachmentsRestored, manifest.Attachments.Count, warnings, snapshot.ManifestSha256);
        try
        {
            await evidence.RecordRestoreAsync(backupId, report, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The restore can finish even if receipt persistence fails after the
            // storage lease was acquired. The UI must then remain unverified.
            warnings.Add("Herstel voltooid, maar het herstelbewijs kon niet worden opgeslagen.");
        }
        return report;
    }

    private async Task<VerifiedBackupSnapshot> CreateVerifiedSnapshotAsync(
        string backupId, string backupDirectory, string manifestPath,
        string targetAttachmentsDirectory, CancellationToken cancellationToken)
    {
        // Stage on the operator-provisioned target attachments volume. This keeps
        // large restores off the container overlay and makes capacity predictable.
        var stagingParent = targetAttachmentsDirectory;
        var snapshotRoot = Path.Combine(stagingParent, SnapshotDirectoryPrefix + Guid.NewGuid().ToString("N"));
        if (Directory.Exists(snapshotRoot) || File.Exists(snapshotRoot))
            throw new IOException("Er kon geen privé-herstelmap worden gemaakt.");

        CreatePrivateDirectory(snapshotRoot);
        try
        {
            var sourceManifestBytes = await ReadBoundedFileAsync(manifestPath, cancellationToken);
            var manifestHash = HashBytes(sourceManifestBytes);
            var stagedManifestPath = Path.Combine(snapshotRoot, "manifest.json");
            await WritePrivateFileAsync(stagedManifestPath, sourceManifestBytes, cancellationToken);

            var stagedManifestBytes = await ReadBoundedFileAsync(stagedManifestPath, cancellationToken);
            if (!string.Equals(HashBytes(stagedManifestBytes), manifestHash, StringComparison.Ordinal))
                throw new InvalidOperationException("Het herstelmanifest kon niet veilig worden vastgezet.");

            BackupManifest manifest;
            try
            {
                manifest = JsonSerializer.Deserialize<BackupManifest>(stagedManifestBytes)
                    ?? throw new InvalidOperationException("Het herstelmanifest is ongeldig.");
            }
            catch (JsonException exception)
            {
                throw new InvalidOperationException("Het herstelmanifest is ongeldig.", exception);
            }

            // Bind the evidence lookup to the exact bytes that were staged and parsed.
            // A source-volume writer cannot swap in a different valid manifest between
            // the hash check and evidence lookup and make this snapshot trusted.
            var sourceEvidence = await evidence.GetAsync(backupId, cancellationToken, manifestHash);
            if (sourceEvidence?.IntegrityVerifiedAt is null
                || manifest.BackupId != backupId
                || manifest.Tables is null
                || manifest.Attachments is null
                || manifest.Tables.Count == 0)
                throw new InvalidOperationException("Back-upintegriteit is niet bevestigd; herstel is geweigerd.");

            // A valid HMAC proves these exact bytes came from a backup, but catalog
            // identifiers still must be safe before they are used as SQL identifiers.
            // Reject malformed and duplicate entries before connecting to the target.
            PostgresIdentifierSafety.ValidateUniqueTableNames(manifest.Tables.Select(table => table?.TableName));

            var sourceDatabaseDirectory = Path.Combine(backupDirectory, "db");
            var sourceAttachmentsDirectory = Path.Combine(backupDirectory, "attachments");
            if (!BackupStorageSafety.IsSafePath(backupDirectory, sourceDatabaseDirectory)
                || !BackupStorageSafety.IsSafePath(backupDirectory, sourceAttachmentsDirectory))
                throw new InvalidOperationException("Onveilige back-upopslag.");

            var stagedDatabaseDirectory = Path.Combine(snapshotRoot, "db");
            var stagedAttachmentsDirectory = Path.Combine(snapshotRoot, "attachments");
            CreatePrivateDirectory(stagedDatabaseDirectory);
            CreatePrivateDirectory(stagedAttachmentsDirectory);

            foreach (var table in manifest.Tables)
            {
                if (table is null || table.SizeBytes < 0)
                    throw new InvalidOperationException("Het herstelmanifest bevat ongeldige tabelmetadata.");
                var sourcePath = SafeRelativePath(sourceDatabaseDirectory, table.FileName, flatOnly: true);
                var stagedPath = SafeRelativePath(stagedDatabaseDirectory, table.FileName, flatOnly: true);
                await CopyAndVerifyAsync(sourcePath, stagedPath, table.SizeBytes, table.Sha256, cancellationToken);
            }

            foreach (var attachment in manifest.Attachments)
            {
                if (attachment is null || attachment.SizeBytes < 0)
                    throw new InvalidOperationException("Het herstelmanifest bevat ongeldige bijlagemetadata.");
                if (IsReservedStagingPath(attachment.RelativePath))
                    throw new InvalidOperationException("Het herstelmanifest gebruikt een gereserveerd bijlagepad.");
                var sourcePath = SafeRelativePath(sourceAttachmentsDirectory, attachment.RelativePath);
                var stagedPath = SafeRelativePath(stagedAttachmentsDirectory, attachment.RelativePath);
                var stagedParent = Path.GetDirectoryName(stagedPath)!;
                CreatePrivateDirectory(stagedParent);
                await CopyAndVerifyAsync(sourcePath, stagedPath, attachment.SizeBytes, attachment.Sha256, cancellationToken);
            }

            return new VerifiedBackupSnapshot(snapshotRoot, stagedDatabaseDirectory,
                stagedAttachmentsDirectory, manifest, manifestHash, stagingParent);
        }
        catch
        {
            DeleteSnapshotDirectory(snapshotRoot, stagingParent);
            throw;
        }
    }

    private static async Task ValidateManifestIdentifiersAsync(string manifestPath, CancellationToken cancellationToken)
    {
        // Reject malformed catalog names before creating even a temporary staging
        // directory under the target attachments root. The exact staged bytes are
        // validated again after their HMAC is checked to close source-volume races.
        var manifestBytes = await ReadBoundedFileAsync(manifestPath, cancellationToken);
        BackupManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<BackupManifest>(manifestBytes)
                ?? throw new InvalidOperationException("Het herstelmanifest is ongeldig.");
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException("Het herstelmanifest is ongeldig.", exception);
        }

        if (manifest.Tables is null || manifest.Tables.Count == 0)
            throw new InvalidOperationException("Het herstelmanifest bevat geen tabellen.");
        PostgresIdentifierSafety.ValidateUniqueTableNames(manifest.Tables.Select(table => table?.TableName));
    }

    private static async Task<byte[]> ReadBoundedFileAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is <= 0 or > MaximumManifestBytes)
            throw new InvalidOperationException("Het herstelmanifest ontbreekt of is te groot.");

        var bytes = new byte[checked((int)stream.Length)];
        await stream.ReadExactlyAsync(bytes, cancellationToken);
        var extra = new byte[1];
        if (await stream.ReadAsync(extra, cancellationToken) != 0)
            throw new InvalidOperationException("Het herstelmanifest is gewijzigd tijdens het lezen.");
        return bytes;
    }

    private static async Task CopyAndVerifyAsync(
        string sourcePath, string destinationPath, long expectedSize, string expectedSha256,
        CancellationToken cancellationToken)
    {
        if (expectedSha256 is not { Length: 64 } || !expectedSha256.All(Uri.IsHexDigit))
            throw new InvalidOperationException("Het herstelmanifest bevat een ongeldige bestandshash.");

        await using var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        await using var destination = CreatePrivateFile(destinationPath);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            total = checked(total + read);
            if (total > expectedSize)
                throw new InvalidOperationException($"Back-upverificatie mislukt voor bestand '{Path.GetFileName(sourcePath)}'.");
            hash.AppendData(buffer, 0, read);
            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        await destination.FlushAsync(cancellationToken);
        RestrictPrivateFile(destinationPath);
        if (total != expectedSize
            || !string.Equals(Convert.ToHexStringLower(hash.GetHashAndReset()), expectedSha256, StringComparison.Ordinal))
            throw new InvalidOperationException($"Back-upverificatie mislukt voor bestand '{Path.GetFileName(sourcePath)}'.");
    }

    private static async Task WritePrivateFileAsync(string path, byte[] contents, CancellationToken cancellationToken)
    {
        await using (var destination = CreatePrivateFile(path))
        {
            await destination.WriteAsync(contents, cancellationToken);
            await destination.FlushAsync(cancellationToken);
        }
        RestrictPrivateFile(path);
    }

    private static FileStream CreatePrivateFile(string path)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan
        };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return new FileStream(path, options);
    }

    private static void CreatePrivateDirectory(string path)
    {
        const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
        }
        else
        {
            Directory.CreateDirectory(path, mode);
            File.SetUnixFileMode(path, mode);
            if (File.GetUnixFileMode(path) != mode)
                throw new IOException("De privé-herstelmap kan niet tot Unix-modus 0700 worden beperkt.");
        }

        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("De privé-herstelmap mag geen symbolische koppeling zijn.");
    }

    private static void RestrictPrivateFile(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            File.SetUnixFileMode(path, mode);
            if (File.GetUnixFileMode(path) != mode)
                throw new IOException("Een herstelbestand kan niet tot Unix-modus 0600 worden beperkt.");
        }
    }

    private static string SafeRelativePath(string root, string relativePath, bool flatOnly = false)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
            throw new InvalidOperationException("Het herstelmanifest bevat een onveilig bestandspad.");
        var segments = relativePath.Replace('\\', '/').Split('/');
        if (segments.Any(segment => segment.Length == 0 || segment is "." or "..")
            || (flatOnly && segments.Length != 1))
            throw new InvalidOperationException("Het herstelmanifest bevat een onveilig bestandspad.");
        var candidate = Path.Combine([root, .. segments]);
        if (!BackupStorageSafety.IsSafePath(root, candidate))
            throw new InvalidOperationException("Het herstelmanifest bevat een onveilig bestandspad.");
        return candidate;
    }

    private static string ValidateEmptyTargetAttachmentsDirectory(string targetAttachmentsDirectory)
    {
        if (string.IsNullOrWhiteSpace(targetAttachmentsDirectory))
            throw new InvalidOperationException("Een doelmap voor bijlagen is vereist.");
        var fullPath = Path.GetFullPath(targetAttachmentsDirectory);
        if (!Directory.Exists(fullPath) || !BackupStorageSafety.IsSafePath(fullPath, fullPath))
            throw new InvalidOperationException("De doelmap voor bijlagen moet een bestaande, veilige map zijn.");
        if (Directory.EnumerateFileSystemEntries(fullPath).Any())
            throw new InvalidOperationException("De doelmap voor bijlagen is niet leeg — herstel vereist een schone doelomgeving.");
        return fullPath;
    }

    private static bool IsReservedStagingPath(string relativePath)
    {
        var firstSegment = relativePath.Replace('\\', '/').Split('/', 2)[0];
        return firstSegment.StartsWith(SnapshotDirectoryPrefix, StringComparison.OrdinalIgnoreCase);
    }

    private static string HashBytes(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static void DeleteSnapshotDirectory(string snapshotRoot, string stagingParent)
    {
        var fullSnapshotRoot = Path.GetFullPath(snapshotRoot);
        var fullStagingParent = Path.GetFullPath(stagingParent);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!Path.GetFileName(fullSnapshotRoot).StartsWith(SnapshotDirectoryPrefix, StringComparison.Ordinal)
            || !string.Equals(Path.GetDirectoryName(fullSnapshotRoot), fullStagingParent, comparison)
            || !BackupStorageSafety.IsSafePath(fullStagingParent, fullSnapshotRoot))
            throw new IOException("De privé-herstelmap is gewijzigd; veilige opschoning is geweigerd.");
        if (Directory.Exists(fullSnapshotRoot)) Directory.Delete(fullSnapshotRoot, recursive: true);
    }

    private static async Task EnsureTargetIsCleanAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        var tables = await TableDiscovery.DiscoverBaseTablesAsync(connection, cancellationToken);
        foreach (var table in tables)
        {
            await using var command = new NpgsqlCommand($"SELECT count(*) FROM \"public\".\"{table}\"", connection);
            var count = (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
            if (count > 0)
            {
                throw new InvalidOperationException(
                    $"Doeldatabase is niet leeg (tabel '{table}' bevat al {count} rij(en)) — herstel vereist een schone doelomgeving.");
            }
        }
    }

    private static async Task EnsureTargetSchemaMatchesAsync(
        NpgsqlConnection connection, string expectedSchema, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT migration_id FROM "public"."__EFMigrationsHistory"
            ORDER BY migration_id DESC LIMIT 1
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        var actualSchema = (string?)await command.ExecuteScalarAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(expectedSchema)
            || !string.Equals(expectedSchema, actualSchema, StringComparison.Ordinal))
            throw new InvalidOperationException("Het doelschema komt niet overeen met de back-up; herstel eerst met de bijbehorende applicatieversie.");
    }

    private static async Task ResetIdentitySequencesAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken cancellationToken)
    {
        var identityColumns = await TableDiscovery.DiscoverIdentityColumnsAsync(connection, cancellationToken);
        foreach (var (table, column) in identityColumns)
        {
            // Discovery validates catalog names, and repeat the check at the SQL
            // boundary so every sequence reset remains safe if its caller changes.
            PostgresIdentifierSafety.RequireSafe(table);
            PostgresIdentifierSafety.RequireSafe(column);
            var sql = $"""
                SELECT setval(
                    pg_get_serial_sequence('public.{table}', '{column}'),
                    GREATEST(COALESCE((SELECT max("{column}") FROM "public"."{table}"), 0), 1),
                    COALESCE((SELECT max("{column}") FROM "public"."{table}"), 0) > 0)
                """;

            await using var command = new NpgsqlCommand(sql, connection, transaction);
            await command.ExecuteScalarAsync(cancellationToken);
        }
    }

    private static async Task<int> RestoreAttachmentsAsync(
        string backupAttachmentsDir, BackupManifest manifest, string targetAttachmentsDirectory, CancellationToken cancellationToken)
    {
        var restored = 0;
        foreach (var attachment in manifest.Attachments)
        {
            var sourcePath = SafeRelativePath(backupAttachmentsDir, attachment.RelativePath);
            var destinationPath = SafeRelativePath(targetAttachmentsDirectory, attachment.RelativePath);
            if (!BackupStorageSafety.IsSafePath(targetAttachmentsDirectory, destinationPath))
                throw new InvalidOperationException("Onveilige doelopslag voor bijlagen.");
            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            // The verified snapshot is inside this target volume, so moving the
            // staged blob avoids a second full-size copy at peak restore time.
            File.Move(sourcePath, destinationPath);

            await VerifyHashAsync(destinationPath, attachment.Sha256, cancellationToken);
            restored++;
        }

        return restored;
    }

    private static async Task VerifyHashAsync(string path, string expectedSha256, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"Back-upbestand ontbreekt: '{Path.GetFileName(path)}'.");
        }

        var actual = await HashAsync(path, cancellationToken);
        if (!string.Equals(actual, expectedSha256, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Back-upverificatie mislukt voor bestand '{Path.GetFileName(path)}': hash komt niet overeen.");
        }
    }

    private static async Task<string> HashAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
    }

    private sealed class VerifiedBackupSnapshot(
        string rootDirectory,
        string databaseDirectory,
        string attachmentsDirectory,
        BackupManifest manifest,
        string manifestSha256,
        string stagingParent) : IAsyncDisposable
    {
        public string DatabaseDirectory { get; } = databaseDirectory;
        public string AttachmentsDirectory { get; } = attachmentsDirectory;
        public BackupManifest Manifest { get; } = manifest;
        public string ManifestSha256 { get; } = manifestSha256;

        public ValueTask DisposeAsync()
        {
            DeleteSnapshotDirectory(rootDirectory, stagingParent);
            return ValueTask.CompletedTask;
        }
    }
}

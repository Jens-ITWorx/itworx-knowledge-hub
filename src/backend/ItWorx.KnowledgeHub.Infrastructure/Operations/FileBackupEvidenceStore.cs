using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Operations;

namespace ItWorx.KnowledgeHub.Infrastructure.Operations;

/// <summary>Stores backup evidence beside each backup while authenticating every
/// verification receipt with a persistent HMAC key outside the backup tree.</summary>
public sealed class FileBackupEvidenceStore(BackupPaths paths, TimeProvider clock) : IBackupEvidenceStore
{
    internal const string ProtectionFile = ".protection.json";
    internal const string IntegrityFile = ".integrity.json";
    private const string RestoreFile = ".restore.json";
    private const int SignatureVersion = 1;
    private const int IntegrityKeyLength = 32;
    private const int SignatureHexLength = 64;

    public async Task<BackupEvidence?> GetAsync(
        string backupId, CancellationToken cancellationToken, string? expectedManifestSha256 = null)
    {
        var directory = DirectoryFor(backupId);
        if (directory is null) return null;
        var hash = await ManifestHashAsync(directory, cancellationToken);
        var protection = await ReadAsync<ProtectionRecord>(directory, ProtectionFile, cancellationToken);
        var integrity = await ReadAsync<SignedVerificationRecord>(directory, IntegrityFile, cancellationToken);
        var restore = await ReadAsync<SignedVerificationRecord>(directory, RestoreFile, cancellationToken);

        // A malformed protection marker is fail-closed for retention. Verification
        // markers are fail-closed for trust: without the external key and valid MAC,
        // editing both the manifest and its adjacent receipt cannot authenticate it.
        var protectedBackup = protection?.Protected ?? File.Exists(Path.Combine(directory, ProtectionFile));
        var validIntegrity = integrity is not null
            && integrity.BackupId == backupId
            && integrity.ManifestSha256 == hash
            && (expectedManifestSha256 is null
                || string.Equals(integrity.ManifestSha256, expectedManifestSha256, StringComparison.Ordinal))
            && ValidTime(integrity.CompletedAt)
            && integrity.Success
            && await HasValidSignatureAsync(integrity, "integrity", cancellationToken);
        var validRestore = restore is not null
            && restore.BackupId == backupId
            && restore.ManifestSha256 == hash
            && ValidTime(restore.CompletedAt)
            && await HasValidSignatureAsync(restore, "restore", cancellationToken);

        return new BackupEvidence(protectedBackup, protection?.Version ?? 0,
            validIntegrity ? integrity!.CompletedAt : null,
            validRestore && restore!.Success ? restore.CompletedAt : null,
            validRestore ? restore!.Success : null);
    }

    public async Task RecordRestoreAsync(string backupId, RestoreReport report, CancellationToken cancellationToken)
    {
        var directory = DirectoryFor(backupId) ?? throw new InvalidOperationException("Back-up niet gevonden.");
        if (report.BackupId != backupId) throw new ArgumentException("Herstelbewijs hoort bij een andere back-up.");
        var currentHash = await ManifestHashAsync(directory, cancellationToken);
        if (report.ManifestSha256 != currentHash)
            throw new IOException("Back-upmanifest is gewijzigd; herstelbewijs is niet opgeslagen.");
        if ((await GetAsync(backupId, cancellationToken))?.IntegrityVerifiedAt is null)
            throw new IOException("Back-upintegriteit is niet bevestigd; herstelbewijs is niet opgeslagen.");

        var key = await ReadIntegrityKeyAsync(createIfMissing: false, cancellationToken)
            ?? throw new IOException("De sleutel voor back-upintegriteitsbewijs ontbreekt of is ongeldig.");
        var success = report.Success && report.Tables.All(t => t.Matches) && report.AttachmentsMatch;
        var record = CreateSignedRecord(key, "restore", backupId, currentHash, clock.GetUtcNow(), success);
        await WriteAsync(directory, RestoreFile, record, cancellationToken);
    }

    public async Task<BackupProtectionResult> SetProtectionAsync(
        string backupId, bool protect, int expectedVersion, Guid actorId, CancellationToken cancellationToken)
    {
        if (!BackupStorageSafety.SafeId(backupId)) return BackupProtectionResult.NotFound;
        await using var lease = BackupStorageSafety.AcquireLease(paths.BackupsRoot);
        var directory = DirectoryFor(backupId);
        if (directory is null) return BackupProtectionResult.NotFound;
        var current = await ReadAsync<ProtectionRecord>(directory, ProtectionFile, cancellationToken);
        if ((current?.Version ?? 0) != expectedVersion) return BackupProtectionResult.Conflict;
        // A broken marker cannot be cleared through a fabricated version zero.
        if (current is null && File.Exists(Path.Combine(directory, ProtectionFile))) return BackupProtectionResult.Conflict;
        await WriteAsync(directory, ProtectionFile, new ProtectionRecord(
            protect, checked(expectedVersion + 1), actorId, clock.GetUtcNow()), cancellationToken);
        return BackupProtectionResult.Updated;
    }

    internal static async Task WriteIntegrityAsync(
        string directory, string backupId, BackupPaths paths, DateTimeOffset verifiedAt, CancellationToken cancellationToken)
    {
        if (!BackupStorageSafety.IsSafePath(paths.BackupsRoot, directory)
            || !BackupStorageSafety.IsSafePath(directory, Path.Combine(directory, "manifest.json")))
            throw new InvalidOperationException("Onveilige back-upopslag.");
        if (!BackupStorageSafety.SafeId(backupId)) throw new InvalidOperationException("Ongeldig back-up-ID.");

        var store = new FileBackupEvidenceStore(paths, TimeProvider.System);
        var key = await store.ReadIntegrityKeyAsync(createIfMissing: true, cancellationToken)
            ?? throw new InvalidOperationException("De sleutel voor back-upintegriteitsbewijs ontbreekt of is ongeldig.");
        var manifestHash = await ManifestHashAsync(directory, cancellationToken);
        var record = CreateSignedRecord(key, "integrity", backupId, manifestHash, verifiedAt, success: true);
        await store.WriteAsync(directory, IntegrityFile, record, cancellationToken);
    }

    private bool ValidTime(DateTimeOffset time) => time > DateTimeOffset.UnixEpoch && time <= clock.GetUtcNow();

    private string? DirectoryFor(string id)
    {
        if (!BackupStorageSafety.SafeId(id)) return null;
        var directory = Path.Combine(paths.BackupsRoot, id);
        return BackupStorageSafety.IsSafePath(paths.BackupsRoot, directory)
            && BackupStorageSafety.IsSafePath(directory, Path.Combine(directory, "manifest.json"))
            && File.Exists(Path.Combine(directory, "manifest.json")) ? directory : null;
    }

    private async Task<bool> HasValidSignatureAsync(
        SignedVerificationRecord record, string purpose, CancellationToken cancellationToken)
    {
        if (record.Version != SignatureVersion
            || record.HmacSha256 is not { Length: SignatureHexLength }
            || !record.HmacSha256.All(Uri.IsHexDigit))
            return false;

        var key = await ReadIntegrityKeyAsync(createIfMissing: false, cancellationToken);
        if (key is null) return false;
        var expected = CreateSignature(key, purpose, record.BackupId, record.ManifestSha256,
            record.CompletedAt, record.Success);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expected),
            Encoding.ASCII.GetBytes(record.HmacSha256.ToLowerInvariant()));
    }

    private async Task<byte[]?> ReadIntegrityKeyAsync(bool createIfMissing, CancellationToken cancellationToken)
    {
        var keyPath = paths.IntegrityKeyPath;
        if (!BackupStorageSafety.IsSafePath(paths.KeysRoot, keyPath)
            || BackupStorageSafety.IsSafePath(paths.BackupsRoot, keyPath))
            throw new InvalidOperationException("De sleutel voor back-upintegriteitsbewijs moet veilig buiten de back-upmap staan.");

        if (!File.Exists(keyPath))
        {
            if (!createIfMissing) return null;
            await CreateIntegrityKeyAsync(keyPath, cancellationToken);
        }

        try
        {
            if (!BackupStorageSafety.IsSafePath(paths.KeysRoot, keyPath)
                || BackupStorageSafety.IsSafePath(paths.BackupsRoot, keyPath))
                throw new InvalidOperationException("De sleutel voor back-upintegriteitsbewijs staat niet veilig buiten de back-upmap.");

            if (!OperatingSystem.IsWindows())
            {
                var ownerOnlyMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                try
                {
                    if (File.GetUnixFileMode(keyPath) != ownerOnlyMode)
                        File.SetUnixFileMode(keyPath, ownerOnlyMode);
                    if (File.GetUnixFileMode(keyPath) != ownerOnlyMode)
                        return null;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
                {
                    if (createIfMissing)
                        throw new InvalidOperationException("De sleutel voor back-upintegriteitsbewijs kan niet tot Unix-modus 0600 worden beperkt.", exception);
                    return null;
                }
            }

            var key = await File.ReadAllBytesAsync(keyPath, cancellationToken);
            return key.Length == IntegrityKeyLength ? key : null;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
        catch (IOException) when (!createIfMissing)
        {
            return null;
        }
        catch (UnauthorizedAccessException) when (!createIfMissing)
        {
            return null;
        }
    }

    private static async Task CreateIntegrityKeyAsync(string keyPath, CancellationToken cancellationToken)
    {
        var keyDirectory = Path.GetDirectoryName(keyPath)!;
        Directory.CreateDirectory(keyDirectory);
        var tempPath = Path.Combine(keyDirectory, ".backup-integrity-key-" + Guid.NewGuid().ToString("N"));
        var key = RandomNumberGenerator.GetBytes(IntegrityKeyLength);
        try
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                Options = FileOptions.WriteThrough
            };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

            await using (var stream = new FileStream(tempPath, options))
            {
                await stream.WriteAsync(key, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            try
            {
                File.Move(tempPath, keyPath);
            }
            catch (IOException) when (File.Exists(keyPath))
            {
                // Another application process created the same persistent key first.
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    private static SignedVerificationRecord CreateSignedRecord(
        byte[] key, string purpose, string backupId, string manifestHash, DateTimeOffset completedAt, bool success) =>
        new(SignatureVersion, backupId, manifestHash, completedAt, success,
            CreateSignature(key, purpose, backupId, manifestHash, completedAt, success));

    private static string CreateSignature(
        byte[] key, string purpose, string backupId, string manifestHash, DateTimeOffset completedAt, bool success)
    {
        var payload = string.Join('\n',
            "itworx-knowledge-hub-backup-evidence-v1",
            purpose,
            backupId,
            manifestHash,
            completedAt.UtcTicks.ToString(CultureInfo.InvariantCulture),
            success ? "1" : "0");
        return Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(payload)));
    }

    private static async Task<string> ManifestHashAsync(string directory, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(Path.Combine(directory, "manifest.json"));
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
    }

    private static async Task<T?> ReadAsync<T>(string directory, string name, CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, name);
        if (!BackupStorageSafety.IsSafePath(directory, path) || !File.Exists(path)) return default;
        try
        {
            if (new FileInfo(path).Length > 16_384) return default;
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<T>(stream, cancellationToken: cancellationToken);
        }
        catch (JsonException) { return default; }
    }

    private async Task WriteAsync<T>(string directory, string name, T record, CancellationToken cancellationToken)
    {
        BackupStorageSafety.EnsurePrivateDirectory(paths.BackupsRoot);
        BackupStorageSafety.EnsurePrivateDirectory(directory);
        var path = Path.Combine(directory, name);
        if (!BackupStorageSafety.IsSafePath(directory, path)) throw new InvalidOperationException("Onveilige back-upopslag.");
        var temp = Path.Combine(directory, ".evidence-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using (var stream = BackupStorageSafety.CreatePrivateFile(temp, options: FileOptions.Asynchronous))
                await JsonSerializer.SerializeAsync(stream, record, cancellationToken: cancellationToken);
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private sealed record ProtectionRecord(bool Protected, int Version, Guid ActorId, DateTimeOffset UpdatedAt);
    private sealed record SignedVerificationRecord(
        int Version, string BackupId, string ManifestSha256, DateTimeOffset CompletedAt, bool Success, string? HmacSha256);
}

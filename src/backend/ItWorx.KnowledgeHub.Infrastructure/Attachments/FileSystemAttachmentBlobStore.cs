using System.Security.Cryptography;
using ItWorx.KnowledgeHub.Application.Attachments;

namespace ItWorx.KnowledgeHub.Infrastructure.Attachments;

/// <summary>
/// Content-addressed filesystem storage: <c>{root}/ab/cd/&lt;full-sha256&gt;</c>
/// (docs/13-attachments.md). The quarantine directory lives *inside* the same root so
/// a commit is a same-filesystem atomic <see cref="File.Move(string, string, bool)"/>,
/// never a cross-volume copy. <c>_quarantine</c> cannot collide with a real blob's
/// 2-character hex prefix directory.
/// </summary>
public sealed class FileSystemAttachmentBlobStore(string rootPath) : IAttachmentBlobStore
{
    private readonly string quarantineDirectory = Path.Combine(rootPath, "_quarantine");

    public async Task<QuarantinedUpload> WriteToQuarantineAsync(Stream content, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(quarantineDirectory);
        var token = Guid.NewGuid().ToString("N");
        var quarantinePath = QuarantinePath(token);

        using var sha256 = SHA256.Create();
        long byteLength = 0;

        await using (var target = new FileStream(quarantinePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
            {
                sha256.TransformBlock(buffer, 0, read, null, 0);
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                byteLength += read;
            }
        }

        sha256.TransformFinalBlock([], 0, 0);
        var hash = Convert.ToHexString(sha256.Hash!).ToLowerInvariant();

        return new QuarantinedUpload(token, hash, byteLength);
    }

    public async Task<byte[]> ReadQuarantinePrefixAsync(string quarantineToken, int maxBytes, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(QuarantinePath(quarantineToken), FileMode.Open, FileAccess.Read, FileShare.Read);
        var buffer = new byte[Math.Min(maxBytes, stream.Length)];
        var totalRead = 0;
        while (totalRead < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(totalRead), cancellationToken);
            if (read == 0)
            {
                break;
            }

            totalRead += read;
        }

        return totalRead == buffer.Length ? buffer : buffer[..totalRead];
    }

    public Task<bool> BlobExistsAsync(string sha256, CancellationToken cancellationToken) =>
        Task.FromResult(File.Exists(BlobPath(sha256)));

    public Task CommitAsync(string quarantineToken, string sha256, CancellationToken cancellationToken)
    {
        var blobPath = BlobPath(sha256);
        Directory.CreateDirectory(Path.GetDirectoryName(blobPath)!);

        // Same filesystem (quarantine lives under the same root as the blob tree), so
        // this is an atomic rename, not a copy — no reader can ever observe a
        // partially written blob at its final path.
        var quarantinePath = QuarantinePath(quarantineToken);
        try
        {
            File.Move(quarantinePath, blobPath, overwrite: false);
        }
        catch (IOException) when (File.Exists(blobPath))
        {
            // A concurrent upload of the same bytes may win the atomic rename after
            // both callers observed that the blob was absent. The final path is
            // content-addressed by the already-computed SHA-256, so an existing file
            // is the same logical blob: discard this duplicate quarantine file and
            // let the serialized database section reuse the committed content.
            File.Delete(quarantinePath);
        }
        return Task.CompletedTask;
    }

    public Task DiscardQuarantineAsync(string quarantineToken, CancellationToken cancellationToken)
    {
        var path = QuarantinePath(quarantineToken);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    public Task<Stream> OpenReadAsync(string sha256, CancellationToken cancellationToken) =>
        Task.FromResult<Stream>(new FileStream(BlobPath(sha256), FileMode.Open, FileAccess.Read, FileShare.Read));

    public async Task<bool> DeleteVerifiedAsync(string sha256, CancellationToken cancellationToken)
    {
        var path = BlobPath(sha256);
        if (!File.Exists(path))
        {
            return false;
        }

        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        var actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken)).ToLowerInvariant();
        if (!string.Equals(actual, sha256, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Attachmentblob-hash wijkt af; fysieke verwijdering geweigerd.");
        }

        stream.Close();
        File.Delete(path);
        return true;
    }

    private string QuarantinePath(string token) => Path.Combine(quarantineDirectory, token);

    private string BlobPath(string sha256)
    {
        var normalized = sha256.ToLowerInvariant();
        return Path.Combine(rootPath, normalized[..2], normalized[2..4], normalized);
    }
}

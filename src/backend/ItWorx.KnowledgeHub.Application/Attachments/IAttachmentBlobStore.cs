namespace ItWorx.KnowledgeHub.Application.Attachments;

public sealed record QuarantinedUpload(string QuarantineToken, string Sha256, long ByteLength);

/// <summary>
/// Physical content-addressed storage for attachment blobs
/// (docs/13-attachments.md — quarantine-then-atomic-move upload pipeline). The
/// physical path is always derived from the content hash alone, never from any
/// caller-supplied filename.
/// </summary>
public interface IAttachmentBlobStore
{
    /// <summary>Streams <paramref name="content"/> once into a same-filesystem
    /// quarantine location while computing its SHA-256 and byte length, so a
    /// subsequent commit can be a fast atomic move rather than a second full copy.
    /// </summary>
    Task<QuarantinedUpload> WriteToQuarantineAsync(Stream content, CancellationToken cancellationToken);

    /// <summary>Reads a bounded prefix of the quarantined file for signature
    /// detection, without loading the whole file into memory.</summary>
    Task<byte[]> ReadQuarantinePrefixAsync(string quarantineToken, int maxBytes, CancellationToken cancellationToken);

    /// <summary>True when a blob with this hash is already stored — the caller should
    /// discard the quarantined duplicate rather than move it
    /// (docs/13-attachments.md — deduplication).</summary>
    Task<bool> BlobExistsAsync(string sha256, CancellationToken cancellationToken);

    /// <summary>Atomically moves a quarantined file into its final content-addressed
    /// location. The caller has already confirmed no blob with this hash exists.
    /// </summary>
    Task CommitAsync(string quarantineToken, string sha256, CancellationToken cancellationToken);

    /// <summary>Removes a quarantined file that will not be committed — every
    /// failure/cancellation path must call this (docs/13-attachments.md).</summary>
    Task DiscardQuarantineAsync(string quarantineToken, CancellationToken cancellationToken);

    Task<Stream> OpenReadAsync(string sha256, CancellationToken cancellationToken);

    /// <summary>Verifies physical bytes against their content address and removes the blob only on a match.</summary>
    Task<bool> DeleteVerifiedAsync(string sha256, CancellationToken cancellationToken);
}

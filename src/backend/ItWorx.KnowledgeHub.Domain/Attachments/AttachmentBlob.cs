namespace ItWorx.KnowledgeHub.Domain.Attachments;

/// <summary>
/// The physical deduplicated content, addressed by its own lowercase SHA-256
/// (docs/13-attachments.md, docs/08-database-schema.md — "attachment_blobs", primary
/// key is the hash itself). Two or more <see cref="AttachmentReference"/> rows may
/// point at the same blob; the blob itself never carries a filename or any
/// caller-supplied metadata.
/// </summary>
public sealed class AttachmentBlob
{
    private AttachmentBlob(
        string sha256,
        long byteLength,
        string detectedMediaType,
        AttachmentDeliveryPolicy deliveryPolicy,
        AttachmentStorageState storageState,
        DateTimeOffset createdAt,
        DateTimeOffset? verifiedAt)
    {
        Sha256 = sha256;
        ByteLength = byteLength;
        DetectedMediaType = detectedMediaType;
        DeliveryPolicy = deliveryPolicy;
        StorageState = storageState;
        CreatedAt = createdAt;
        VerifiedAt = verifiedAt;
    }

    /// <summary>64-character lowercase hex SHA-256 — also the primary key and the
    /// blob's physical storage path component.</summary>
    public string Sha256 { get; private set; }

    public long ByteLength { get; private set; }

    public string DetectedMediaType { get; private set; }

    public AttachmentDeliveryPolicy DeliveryPolicy { get; private set; }

    public AttachmentStorageState StorageState { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? VerifiedAt { get; private set; }

    public static AttachmentBlob Create(
        string sha256,
        long byteLength,
        string detectedMediaType,
        AttachmentDeliveryPolicy deliveryPolicy,
        DateTimeOffset now)
    {
        if (sha256.Length != 64)
        {
            throw new ArgumentException("SHA-256 must be exactly 64 hex characters.", nameof(sha256));
        }

        return new AttachmentBlob(
            sha256.ToLowerInvariant(),
            byteLength,
            detectedMediaType,
            deliveryPolicy,
            AttachmentStorageState.Stored,
            now,
            verifiedAt: null);
    }

    /// <summary>Recomputing and matching the hash after an atomic move (or during a
    /// scheduled integrity scan) confirms the blob was written correctly
    /// (docs/13-attachments.md — "new blobs are verified after atomic move").</summary>
    public void MarkVerified(DateTimeOffset now)
    {
        StorageState = AttachmentStorageState.Verified;
        VerifiedAt = now;
    }

    public void MarkCorrupt() => StorageState = AttachmentStorageState.Corrupt;

    public void MarkMissing() => StorageState = AttachmentStorageState.Missing;
}

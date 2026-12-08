namespace ItWorx.KnowledgeHub.Domain.Attachments;

/// <summary>
/// A logical, workspace-scoped attachment: the safe display filename and descriptive
/// metadata a user actually sees, pointing at a physical <see cref="AttachmentBlob"/>
/// by hash. Deleting a reference is always logical first — retention protects
/// accidental deletion (docs/13-attachments.md, docs/09-data-safety).
/// </summary>
public sealed class AttachmentReference
{
    private AttachmentReference(
        Guid id,
        Guid workspaceId,
        string blobSha256,
        string originalFilename,
        string? description,
        string? altText,
        string? caption,
        Guid uploadedBy,
        DateTimeOffset createdAt,
        DateTimeOffset? trashedAt)
    {
        Id = id;
        WorkspaceId = workspaceId;
        BlobSha256 = blobSha256;
        OriginalFilename = originalFilename;
        Description = description;
        AltText = altText;
        Caption = caption;
        UploadedBy = uploadedBy;
        CreatedAt = createdAt;
        TrashedAt = trashedAt;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public string BlobSha256 { get; private set; }

    /// <summary>Sanitized display filename only — never used to derive a physical
    /// storage path (docs/13-attachments.md: "the physical path never contains the
    /// user's filename").</summary>
    public string OriginalFilename { get; private set; }

    public string? Description { get; private set; }

    public string? AltText { get; private set; }

    public string? Caption { get; private set; }

    public Guid UploadedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? TrashedAt { get; private set; }

    public bool IsTrashed => TrashedAt is not null;

    public static AttachmentReference Create(
        Guid workspaceId,
        string blobSha256,
        string originalFilename,
        Guid uploadedBy,
        DateTimeOffset now)
    {
        return new AttachmentReference(
            Guid.NewGuid(),
            workspaceId,
            blobSha256.ToLowerInvariant(),
            originalFilename,
            description: null,
            altText: null,
            caption: null,
            uploadedBy,
            now,
            trashedAt: null);
    }

    public void UpdateMetadata(string? description, string? altText, string? caption)
    {
        Description = description;
        AltText = altText;
        Caption = caption;
    }

    public void Trash(DateTimeOffset now)
    {
        TrashedAt ??= now;
    }
}

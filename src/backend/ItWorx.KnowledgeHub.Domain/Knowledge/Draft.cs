namespace ItWorx.KnowledgeHub.Domain.Knowledge;

/// <summary>
/// User-private mutable work in progress, based on a specific base revision. A draft
/// never silently publishes (docs/07-domain-model.md). <see cref="DraftKey"/> is either
/// an existing page's ID (editing) or a stable client-generated key for a page that does
/// not exist yet (composing).
///
/// V2-R1 (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md, audit finding M3)
/// widened this from title+Markdown only to the full set of fields the editor lets a
/// user actually change: a metadata-only edit (only tags, only document type/status,
/// only the change summary) must survive autosave/recovery exactly like a content
/// edit does, not be silently dropped. <see cref="Tags"/>/<see cref="DocumentType"/>/
/// <see cref="DocumentStatus"/>/<see cref="ChangeSummary"/> are new, nullable columns
/// on the existing table — additive, so every pre-existing draft row (with no
/// captured metadata) remains perfectly valid; it just carries no extra metadata,
/// exactly as if the user had not touched any of those fields yet.
/// </summary>
public sealed class Draft
{
    private Draft(
        Guid id,
        Guid workspaceId,
        Guid userId,
        string draftKey,
        Guid? pageId,
        long? baseRevisionNumber,
        string title,
        string markdown,
        string[] tagsValue,
        string? documentType,
        string? documentStatus,
        string? changeSummary,
        DateTimeOffset updatedAt,
        DateTimeOffset expiresAt)
    {
        Id = id;
        WorkspaceId = workspaceId;
        UserId = userId;
        DraftKey = draftKey;
        PageId = pageId;
        BaseRevisionNumber = baseRevisionNumber;
        Title = title;
        Markdown = markdown;
        TagsValue = tagsValue;
        DocumentType = documentType;
        DocumentStatus = documentStatus;
        ChangeSummary = changeSummary;
        UpdatedAt = updatedAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Guid UserId { get; private set; }

    public string DraftKey { get; private set; }

    public Guid? PageId { get; private set; }

    public long? BaseRevisionNumber { get; private set; }

    public string Title { get; private set; }

    public string Markdown { get; private set; }

    public string[] TagsValue { get; private set; }

    public IReadOnlyList<string> Tags => TagsValue;

    public string? DocumentType { get; private set; }

    public string? DocumentStatus { get; private set; }

    public string? ChangeSummary { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public static Draft Create(
        Guid workspaceId,
        Guid userId,
        string draftKey,
        Guid? pageId,
        long? baseRevisionNumber,
        string title,
        string markdown,
        IReadOnlyList<string>? tags,
        string? documentType,
        string? documentStatus,
        string? changeSummary,
        DateTimeOffset now,
        TimeSpan lifespan)
    {
        return new Draft(
            Guid.NewGuid(),
            workspaceId,
            userId,
            draftKey,
            pageId,
            baseRevisionNumber,
            title,
            markdown,
            [.. tags ?? []],
            documentType,
            documentStatus,
            changeSummary,
            now,
            now.Add(lifespan));
    }

    public void Update(
        string title,
        string markdown,
        IReadOnlyList<string>? tags,
        string? documentType,
        string? documentStatus,
        string? changeSummary,
        DateTimeOffset now,
        TimeSpan lifespan)
    {
        Title = title;
        Markdown = markdown;
        TagsValue = [.. tags ?? []];
        DocumentType = documentType;
        DocumentStatus = documentStatus;
        ChangeSummary = changeSummary;
        UpdatedAt = now;
        ExpiresAt = now.Add(lifespan);
    }
}

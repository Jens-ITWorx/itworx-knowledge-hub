namespace ItWorx.KnowledgeHub.Domain.Knowledge;

/// <summary>
/// The current published state and tree location of one page. Immutable history lives
/// separately in <c>page_revisions</c> (docs/07-domain-model.md); this aggregate holds
/// only the current, editable state.
/// </summary>
public sealed class Page
{
    private Page(
        Guid id,
        Guid workspaceId,
        Guid? parentPageId,
        string sortKeyValue,
        string titleValue,
        string slugValue,
        string markdown,
        DocumentType documentType,
        DocumentStatus documentStatus,
        long currentRevisionNumber,
        string contentHash,
        Guid? createdBy,
        Guid? updatedBy,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        DateTimeOffset? publishedAt,
        DateTimeOffset? trashedAt,
        DateTimeOffset? purgeAfter)
    {
        Id = id;
        WorkspaceId = workspaceId;
        ParentPageId = parentPageId;
        SortKeyValue = sortKeyValue;
        TitleValue = titleValue;
        SlugValue = slugValue;
        Markdown = markdown;
        DocumentType = documentType;
        DocumentStatus = documentStatus;
        CurrentRevisionNumber = currentRevisionNumber;
        ContentHash = contentHash;
        CreatedBy = createdBy;
        UpdatedBy = updatedBy;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
        PublishedAt = publishedAt;
        TrashedAt = trashedAt;
        PurgeAfter = purgeAfter;
        TagsValue = [];
    }

    /// <summary>Persisted, mapped tag list (docs/07-domain-model.md: display casing
    /// preserved, workspace-scoped uniqueness is enforced by <see cref="ReplaceTags"/>'s
    /// normalization rather than a separate join table — a deliberate M3 simplification,
    /// see docs/adr/ADR-012-m3-discovery-revisions-search.md).</summary>
    public string[] TagsValue { get; private set; }

    public IReadOnlyList<string> Tags => TagsValue;

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Guid? ParentPageId { get; private set; }

    public string SortKeyValue { get; private set; }

    public SortKey SortKey => Knowledge.SortKey.Parse(SortKeyValue);

    public string TitleValue { get; private set; }

    public PageTitle Title => PageTitle.Create(TitleValue);

    public string SlugValue { get; private set; }

    public PageSlug Slug => PageSlug.FromTitle(TitleValue);

    public string Markdown { get; private set; }

    public DocumentType DocumentType { get; private set; }

    public DocumentStatus DocumentStatus { get; private set; }

    public long CurrentRevisionNumber { get; private set; }

    public string ContentHash { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public DateTimeOffset? TrashedAt { get; private set; }

    public DateTimeOffset? PurgeAfter { get; private set; }

    public bool IsTrashed => TrashedAt is not null;

    /// <summary>Who last confirmed the content as checked (M10 L08). Null when the page
    /// was never reviewed; existing pages start unreviewed, never with a false claim.</summary>
    public Guid? ReviewedBy { get; private set; }

    public DateTimeOffset? ReviewedAt { get; private set; }

    /// <summary>The content revision that was reviewed.</summary>
    public long? ReviewedRevisionNumber { get; private set; }

    /// <summary>True only while the reviewed revision is still the current one; any
    /// later published revision makes the review visibly out of date.</summary>
    public bool IsReviewCurrent => ReviewedRevisionNumber is { } reviewed && reviewed == CurrentRevisionNumber;

    /// <summary>Records that <paramref name="reviewer"/> checked the current revision.
    /// This is metadata about the content, not a content change: it creates no revision
    /// and does not change <see cref="UpdatedAt"/>.</summary>
    public void MarkReviewed(Guid reviewer, DateTimeOffset now)
    {
        if (reviewer == Guid.Empty)
        {
            throw new ArgumentException("A reviewer is required.", nameof(reviewer));
        }

        if (IsTrashed)
        {
            throw new InvalidOperationException("A trashed page cannot be reviewed.");
        }

        ReviewedBy = reviewer;
        ReviewedAt = now;
        ReviewedRevisionNumber = CurrentRevisionNumber;
    }

    public static Page Create(
        Guid workspaceId,
        Guid? parentPageId,
        SortKey sortKey,
        PageTitle title,
        DocumentType documentType,
        string markdown,
        Guid createdBy,
        DateTimeOffset now) =>
        Create(workspaceId, parentPageId, sortKey, title, documentType, DocumentStatus.Draft, markdown, createdBy, now);

    /// <summary>Creates a page with an explicit initial document status for trusted,
    /// already-reviewed publication flows. Interactive creation continues to use the
    /// overload above, which intentionally defaults to <see cref="DocumentStatus.Draft"/>.</summary>
    public static Page Create(
        Guid workspaceId,
        Guid? parentPageId,
        SortKey sortKey,
        PageTitle title,
        DocumentType documentType,
        DocumentStatus documentStatus,
        string markdown,
        Guid createdBy,
        DateTimeOffset now)
    {
        var id = Guid.NewGuid();
        return new Page(
            id,
            workspaceId,
            parentPageId,
            sortKey.Value,
            title.Value,
            PageSlug.FromTitle(title.Value).Value,
            markdown,
            documentType,
            documentStatus,
            currentRevisionNumber: 1,
            contentHash: ContentHashOf(markdown),
            createdBy: createdBy,
            updatedBy: createdBy,
            createdAt: now,
            updatedAt: now,
            publishedAt: now,
            trashedAt: null,
            purgeAfter: null);
    }

    /// <summary>Applies an edit and advances the revision number. The caller is
    /// responsible for persisting a matching immutable <c>PageRevision</c> snapshot in
    /// the same transaction — this method only mutates current state.</summary>
    public void Publish(
        PageTitle title,
        string markdown,
        DocumentType documentType,
        DocumentStatus documentStatus,
        Guid updatedBy,
        DateTimeOffset now)
    {
        if (IsTrashed)
        {
            throw new InvalidOperationException("A trashed page cannot be edited; restore it first.");
        }

        TitleValue = title.Value;
        SlugValue = PageSlug.FromTitle(title.Value).Value;
        Markdown = markdown;
        DocumentType = documentType;
        DocumentStatus = documentStatus;
        ContentHash = ContentHashOf(markdown);
        CurrentRevisionNumber += 1;
        UpdatedBy = updatedBy;
        UpdatedAt = now;
        PublishedAt = now;
    }

    public void MoveTo(Guid? newParentPageId, SortKey newSortKey, Guid updatedBy, DateTimeOffset now)
    {
        if (IsTrashed)
        {
            throw new InvalidOperationException("A trashed page cannot be moved; restore it first.");
        }

        if (newParentPageId == Id)
        {
            throw new InvalidOperationException("A page cannot be its own parent.");
        }

        ParentPageId = newParentPageId;
        SortKeyValue = newSortKey.Value;
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }

    public void Trash(Guid trashedBy, DateTimeOffset now, TimeSpan retention)
    {
        if (IsTrashed)
        {
            return;
        }

        TrashedAt = now;
        PurgeAfter = now.Add(retention);
        UpdatedBy = trashedBy;
        UpdatedAt = now;
    }

    public void Restore(Guid restoredBy, DateTimeOffset now)
    {
        if (!IsTrashed)
        {
            return;
        }

        TrashedAt = null;
        PurgeAfter = null;
        UpdatedBy = restoredBy;
        UpdatedAt = now;
    }

    public const int MaxTagCount = 25;
    public const int MaxTagLength = 64;

    /// <summary>Normalizes and replaces the page's tag list: trims whitespace, drops
    /// empty entries, de-duplicates case-insensitively (keeping the first-seen display
    /// casing), and bounds count/length. Does not itself advance the revision or
    /// touch <see cref="UpdatedAt"/> — tags are workspace-scoped labels, not part of the
    /// versioned content snapshot.</summary>
    public void ReplaceTags(IEnumerable<string> tags)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var normalized = new List<string>();

        foreach (var raw in tags)
        {
            var trimmed = raw.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (trimmed.Length > MaxTagLength)
            {
                trimmed = trimmed[..MaxTagLength];
            }

            if (seen.Add(trimmed) && normalized.Count < MaxTagCount)
            {
                normalized.Add(trimmed);
            }
        }

        TagsValue = [.. normalized];
    }

    private static string ContentHashOf(string markdown)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(markdown);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
    }
}

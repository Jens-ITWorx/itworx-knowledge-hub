namespace ItWorx.KnowledgeHub.Domain.Knowledge;

public enum TagOperationKind
{
    /// <summary>One or more labels become one target label (rename or merge).</summary>
    Rename = 0,

    /// <summary>One or more labels are removed from every page.</summary>
    Remove = 1
}

/// <summary>
/// A workspace-wide label change (M12, ADR-044). Labels are not part of the versioned page
/// content, so every operation keeps each affected page's labels before and after the
/// change. That makes the operation reviewable and safely reversible.
/// </summary>
public sealed class TagOperation
{
    public const int MaxSourceTags = 20;

    private readonly List<TagOperationItem> _items = [];

    private TagOperation()
    {
        SourceTagsValue = [];
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public TagOperationKind Kind { get; private set; }

    public string[] SourceTagsValue { get; private set; }

    public IReadOnlyList<string> SourceTags => SourceTagsValue;

    public string? TargetTag { get; private set; }

    public int AffectedPageCount { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? UndoneBy { get; private set; }

    public DateTimeOffset? UndoneAt { get; private set; }

    public bool IsUndone => UndoneAt is not null;

    public IReadOnlyList<TagOperationItem> Items => _items;

    /// <summary>Validates and normalizes the request. Throws <see cref="ArgumentException"/>
    /// for an empty, oversized or no-op request.</summary>
    public static TagOperation Create(
        Guid workspaceId,
        TagOperationKind kind,
        IEnumerable<string> sourceTags,
        string? targetTag,
        Guid createdBy,
        DateTimeOffset now)
    {
        if (workspaceId == Guid.Empty || createdBy == Guid.Empty)
        {
            throw new ArgumentException("Workspace and actor are required.");
        }

        var sources = NormalizeLabels(sourceTags);
        if (sources.Count is 0 or > MaxSourceTags)
        {
            throw new ArgumentException($"Kies tussen 1 en {MaxSourceTags} labels.");
        }

        string? target = null;
        if (kind == TagOperationKind.Rename)
        {
            target = NormalizeLabel(targetTag) ?? throw new ArgumentException("Een nieuw label is verplicht.");
            if (sources.Count == 1 && string.Equals(sources[0], target, StringComparison.Ordinal))
            {
                throw new ArgumentException("Het nieuwe label is gelijk aan het huidige.");
            }
        }
        else if (kind != TagOperationKind.Remove)
        {
            throw new ArgumentException("Onbekende labelbewerking.");
        }

        return new TagOperation
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            Kind = kind,
            SourceTagsValue = [.. sources],
            TargetTag = target,
            CreatedBy = createdBy,
            CreatedAt = now
        };
    }

    /// <summary>Applies the operation to one page and records the before/after labels when
    /// they actually change.</summary>
    public bool ApplyTo(Page page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.WorkspaceId != WorkspaceId)
        {
            throw new InvalidOperationException("Page belongs to another workspace.");
        }

        var before = page.Tags.ToArray();
        var sources = new HashSet<string>(SourceTagsValue, StringComparer.OrdinalIgnoreCase);
        var next = new List<string>(before.Length);
        foreach (var tag in before)
        {
            if (!sources.Contains(tag))
            {
                next.Add(tag);
            }
            else if (Kind == TagOperationKind.Rename)
            {
                next.Add(TargetTag!);
            }
        }

        page.ReplaceTags(next);
        var after = page.Tags.ToArray();
        if (before.SequenceEqual(after, StringComparer.Ordinal))
        {
            return false;
        }

        _items.Add(new TagOperationItem(Id, page.Id, before, after));
        AffectedPageCount = _items.Count;
        return true;
    }

    /// <summary>Restores the labels a page had before this operation, but only when the
    /// page still has exactly the labels this operation left. Later edits win.</summary>
    public bool RestorePage(Page page, TagOperationItem item)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(item);
        if (item.OperationId != Id || item.PageId != page.Id)
        {
            throw new InvalidOperationException("Item does not belong to this operation and page.");
        }

        if (!page.Tags.SequenceEqual(item.TagsAfterValue, StringComparer.Ordinal))
        {
            return false;
        }

        page.ReplaceTags(item.TagsBeforeValue);
        return true;
    }

    public void MarkUndone(Guid actor, DateTimeOffset now)
    {
        if (IsUndone)
        {
            throw new InvalidOperationException("Deze labelbewerking is al ongedaan gemaakt.");
        }

        UndoneBy = actor;
        UndoneAt = now;
    }

    public static string? NormalizeLabel(string? label)
    {
        if (label is null)
        {
            return null;
        }

        var trimmed = label.Trim();
        if (trimmed.Length == 0 || trimmed.Any(char.IsControl))
        {
            return null;
        }

        return trimmed.Length > Page.MaxTagLength ? trimmed[..Page.MaxTagLength] : trimmed;
    }

    private static List<string> NormalizeLabels(IEnumerable<string> labels)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var label in labels ?? [])
        {
            if (NormalizeLabel(label) is { } normalized && seen.Add(normalized))
            {
                result.Add(normalized);
            }
        }

        return result;
    }
}

/// <summary>The labels of one page before and after a <see cref="TagOperation"/>.</summary>
public sealed class TagOperationItem
{
    private TagOperationItem()
    {
        TagsBeforeValue = [];
        TagsAfterValue = [];
    }

    internal TagOperationItem(Guid operationId, Guid pageId, string[] before, string[] after)
    {
        OperationId = operationId;
        PageId = pageId;
        TagsBeforeValue = before;
        TagsAfterValue = after;
    }

    public Guid OperationId { get; private set; }

    public Guid PageId { get; private set; }

    public string[] TagsBeforeValue { get; private set; }

    public string[] TagsAfterValue { get; private set; }
}

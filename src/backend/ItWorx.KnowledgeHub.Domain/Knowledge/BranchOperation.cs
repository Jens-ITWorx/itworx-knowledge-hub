namespace ItWorx.KnowledgeHub.Domain.Knowledge;

public enum BranchOperationKind
{
    /// <summary>Every page in the branch gets one document status (a new revision each).</summary>
    SetStatus = 0,

    /// <summary>Labels are added to every page in the branch.</summary>
    AddLabels = 1,

    /// <summary>Labels are removed from every page in the branch.</summary>
    RemoveLabels = 2
}

/// <summary>
/// One change applied to a page and all its non-trashed descendants (ADR-047). Like a
/// <see cref="TagOperation"/>, every changed page is recorded with its state before and
/// after, so the operation is reviewable and can be undone without overwriting later work.
/// A status change publishes a new revision (status is part of the versioned snapshot);
/// labels are not versioned, so only the before/after labels are kept.
/// </summary>
public sealed class BranchOperation
{
    public const int MaxLabels = 10;
    public const int MaxPages = 2000;

    private readonly List<BranchOperationItem> _items = [];

    private BranchOperation()
    {
        LabelsValue = [];
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Guid RootPageId { get; private set; }

    public string RootTitle { get; private set; } = "";

    public BranchOperationKind Kind { get; private set; }

    public DocumentStatus? TargetStatus { get; private set; }

    public string[] LabelsValue { get; private set; }

    public IReadOnlyList<string> Labels => LabelsValue;

    public int AffectedPageCount { get; private set; }

    /// <summary>Pages that could not take every requested label because they already carry
    /// the maximum number of labels; they are left unchanged.</summary>
    public int SkippedPageCount { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? UndoneBy { get; private set; }

    public DateTimeOffset? UndoneAt { get; private set; }

    public bool IsUndone => UndoneAt is not null;

    public IReadOnlyList<BranchOperationItem> Items => _items;

    /// <summary>Validates and normalizes the request. Throws <see cref="ArgumentException"/>
    /// for an empty or invalid request.</summary>
    public static BranchOperation Create(
        Guid workspaceId,
        Page root,
        BranchOperationKind kind,
        DocumentStatus? targetStatus,
        IEnumerable<string>? labels,
        Guid createdBy,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (workspaceId == Guid.Empty || createdBy == Guid.Empty || root.WorkspaceId != workspaceId)
        {
            throw new ArgumentException("Workspace, page and actor are required.");
        }

        if (root.IsTrashed)
        {
            throw new ArgumentException("Een pagina in de prullenbak kan je niet als tak bewerken.");
        }

        var operation = new BranchOperation
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            RootPageId = root.Id,
            RootTitle = root.TitleValue,
            Kind = kind,
            CreatedBy = createdBy,
            CreatedAt = now
        };

        switch (kind)
        {
            case BranchOperationKind.SetStatus:
                if (targetStatus is not { } status || !Enum.IsDefined(status))
                {
                    throw new ArgumentException("Kies een geldige status.");
                }

                operation.TargetStatus = status;
                break;
            case BranchOperationKind.AddLabels:
            case BranchOperationKind.RemoveLabels:
                var normalized = NormalizeLabels(labels);
                if (normalized.Count is 0 or > MaxLabels)
                {
                    throw new ArgumentException($"Kies tussen 1 en {MaxLabels} labels.");
                }

                operation.LabelsValue = [.. normalized];
                break;
            default:
                throw new ArgumentException("Onbekende takbewerking.");
        }

        return operation;
    }

    /// <summary>Applies the operation to one page of the branch. Returns true when the page
    /// changed; a status change then publishes a new revision that the caller must store.</summary>
    public bool ApplyTo(Page page, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.WorkspaceId != WorkspaceId)
        {
            throw new InvalidOperationException("Page belongs to another workspace.");
        }

        if (page.IsTrashed)
        {
            return false;
        }

        var tagsBefore = page.Tags.ToArray();
        var statusBefore = page.DocumentStatus;
        switch (Kind)
        {
            case BranchOperationKind.SetStatus:
                if (statusBefore == TargetStatus)
                {
                    return false;
                }

                page.Publish(page.Title, page.Markdown, page.DocumentType, TargetStatus!.Value, CreatedBy, now);
                _items.Add(new BranchOperationItem(Id, page.Id, statusBefore, TargetStatus, page.CurrentRevisionNumber, tagsBefore, tagsBefore));
                break;
            case BranchOperationKind.AddLabels:
                var missing = LabelsValue.Where(label => !tagsBefore.Contains(label, StringComparer.OrdinalIgnoreCase)).ToArray();
                if (missing.Length == 0)
                {
                    return false;
                }

                if (tagsBefore.Length + missing.Length > Page.MaxTagCount)
                {
                    SkippedPageCount++;
                    return false;
                }

                page.ReplaceTags(tagsBefore.Concat(missing));
                _items.Add(new BranchOperationItem(Id, page.Id, statusBefore, null, null, tagsBefore, page.Tags.ToArray()));
                break;
            case BranchOperationKind.RemoveLabels:
                var remove = new HashSet<string>(LabelsValue, StringComparer.OrdinalIgnoreCase);
                if (!tagsBefore.Any(remove.Contains))
                {
                    return false;
                }

                page.ReplaceTags(tagsBefore.Where(tag => !remove.Contains(tag)));
                _items.Add(new BranchOperationItem(Id, page.Id, statusBefore, null, null, tagsBefore, page.Tags.ToArray()));
                break;
        }

        AffectedPageCount = _items.Count;
        return true;
    }

    /// <summary>Puts one page back as it was before this operation, but only when nothing
    /// changed it since: for a status change the page must still be at the revision this
    /// operation created, for labels it must still have exactly the labels it left. Later
    /// work always wins. A restored status is a new revision, never a rewrite of history.</summary>
    public bool RestorePage(Page page, BranchOperationItem item, Guid actor, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(item);
        if (item.OperationId != Id || item.PageId != page.Id)
        {
            throw new InvalidOperationException("Item does not belong to this operation and page.");
        }

        if (page.IsTrashed)
        {
            return false;
        }

        if (Kind == BranchOperationKind.SetStatus)
        {
            if (page.CurrentRevisionNumber != item.RevisionAfter || page.DocumentStatus != item.StatusAfter)
            {
                return false;
            }

            page.Publish(page.Title, page.Markdown, page.DocumentType, item.StatusBefore, actor, now);
            return true;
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
            throw new InvalidOperationException("Deze takbewerking is al ongedaan gemaakt.");
        }

        UndoneBy = actor;
        UndoneAt = now;
    }

    private static List<string> NormalizeLabels(IEnumerable<string>? labels)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var label in labels ?? [])
        {
            if (TagOperation.NormalizeLabel(label) is { } normalized && seen.Add(normalized))
            {
                result.Add(normalized);
            }
        }

        return result;
    }
}

/// <summary>One page's state before and after a <see cref="BranchOperation"/>.</summary>
public sealed class BranchOperationItem
{
    private BranchOperationItem()
    {
        TagsBeforeValue = [];
        TagsAfterValue = [];
    }

    internal BranchOperationItem(
        Guid operationId, Guid pageId, DocumentStatus statusBefore, DocumentStatus? statusAfter, long? revisionAfter, string[] tagsBefore, string[] tagsAfter)
    {
        OperationId = operationId;
        PageId = pageId;
        StatusBefore = statusBefore;
        StatusAfter = statusAfter;
        RevisionAfter = revisionAfter;
        TagsBeforeValue = tagsBefore;
        TagsAfterValue = tagsAfter;
    }

    public Guid OperationId { get; private set; }

    public Guid PageId { get; private set; }

    public DocumentStatus StatusBefore { get; private set; }

    /// <summary>The status this operation set; null for a label operation.</summary>
    public DocumentStatus? StatusAfter { get; private set; }

    /// <summary>The revision this operation published; null for a label operation.</summary>
    public long? RevisionAfter { get; private set; }

    public string[] TagsBeforeValue { get; private set; }

    public string[] TagsAfterValue { get; private set; }
}

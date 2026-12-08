namespace ItWorx.KnowledgeHub.Domain.Knowledge;

public enum PageLinkResolutionState
{
    Resolved = 0,
    Ambiguous = 1,
    Unresolved = 2
}

/// <summary>
/// A derived relation from one authored <c>[[Target title]]</c> internal link. Fully
/// rebuildable from the current page content — deleting and re-inserting these rows on
/// every publish is the intended lifecycle, not an update-in-place
/// (docs/07-domain-model.md, docs/11-markdown-and-linking.md).
/// </summary>
public sealed class PageLink
{
    private PageLink(
        Guid id,
        Guid sourcePageId,
        long sourceRevisionNumber,
        int occurrenceIndex,
        string targetText,
        string? displayLabel,
        Guid? targetPageId,
        PageLinkResolutionState resolutionState)
    {
        Id = id;
        SourcePageId = sourcePageId;
        SourceRevisionNumber = sourceRevisionNumber;
        OccurrenceIndex = occurrenceIndex;
        TargetText = targetText;
        DisplayLabel = displayLabel;
        TargetPageId = targetPageId;
        ResolutionState = resolutionState;
    }

    public Guid Id { get; private set; }

    public Guid SourcePageId { get; private set; }

    public long SourceRevisionNumber { get; private set; }

    public int OccurrenceIndex { get; private set; }

    public string TargetText { get; private set; }

    public string? DisplayLabel { get; private set; }

    public Guid? TargetPageId { get; private set; }

    public PageLinkResolutionState ResolutionState { get; private set; }

    public static PageLink Create(
        Guid sourcePageId,
        long sourceRevisionNumber,
        int occurrenceIndex,
        string targetText,
        string? displayLabel,
        Guid? targetPageId,
        PageLinkResolutionState resolutionState)
    {
        return new PageLink(
            Guid.NewGuid(),
            sourcePageId,
            sourceRevisionNumber,
            occurrenceIndex,
            targetText,
            displayLabel,
            targetPageId,
            resolutionState);
    }
}

using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge;

/// <summary>A label in use, with the display casing used most often.</summary>
public sealed record TagUsage(string Tag, int ActivePageCount, int TrashedPageCount);

public sealed record TagOperationSummary(
    Guid Id,
    TagOperationKind Kind,
    IReadOnlyList<string> SourceTags,
    string? TargetTag,
    int AffectedPageCount,
    Guid CreatedBy,
    string? CreatedByName,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UndoneAt);

/// <summary>Persistence for workspace-wide label operations (M12, ADR-044).</summary>
public interface ITagCurationRepository
{
    Task<IReadOnlyList<TagUsage>> ListTagsAsync(Guid workspaceId, CancellationToken cancellationToken);

    /// <summary>Pages in the workspace (including trashed ones, so a restored page carries
    /// the same labels) that have any of <paramref name="tags"/>, compared
    /// case-insensitively.</summary>
    Task<IReadOnlyList<Page>> FindPagesWithAnyTagAsync(
        Guid workspaceId, IReadOnlyCollection<string> tags, bool track, CancellationToken cancellationToken);

    Task<IReadOnlyList<Page>> FindPagesAsync(Guid workspaceId, IReadOnlyCollection<Guid> pageIds, CancellationToken cancellationToken);

    void Add(TagOperation operation);

    Task<TagOperation?> FindOperationAsync(Guid workspaceId, Guid operationId, CancellationToken cancellationToken);

    Task<IReadOnlyList<TagOperationSummary>> ListOperationsAsync(Guid workspaceId, int limit, CancellationToken cancellationToken);

    /// <summary>Saves the unit of work. Returns false when a page changed concurrently;
    /// nothing is saved in that case.</summary>
    Task<bool> SaveAsync(CancellationToken cancellationToken);
}

public enum ReviewQueueState
{
    /// <summary>The page was never marked as checked.</summary>
    Never,

    /// <summary>A newer revision was published after the last review.</summary>
    Outdated,

    /// <summary>The current revision was reviewed, but longer ago than the due age.</summary>
    Due
}

public sealed record ReviewQueueItem(
    Guid PageId,
    string Title,
    string Slug,
    DocumentType DocumentType,
    string? ParentTitle,
    DateTimeOffset UpdatedAt,
    long CurrentRevisionNumber,
    DateTimeOffset? ReviewedAt,
    long? ReviewedRevisionNumber);

public sealed record ReviewQueueResult(IReadOnlyList<ReviewQueueItem> Items, string? NextCursor);

public sealed record ReviewQueueSummary(int Never, int Outdated, int Due, int Current);

/// <summary>Read model for the content-review overview (M12).</summary>
public interface IPageReviewQueueReader
{
    Task<ReviewQueueSummary> GetSummaryAsync(Guid workspaceId, DateTimeOffset dueBefore, CancellationToken cancellationToken);

    /// <returns><see langword="null"/> when <paramref name="cursor"/> is malformed.</returns>
    Task<ReviewQueueResult?> ListAsync(
        Guid workspaceId,
        ReviewQueueState state,
        DateTimeOffset dueBefore,
        string? cursor,
        int limit,
        CancellationToken cancellationToken);
}

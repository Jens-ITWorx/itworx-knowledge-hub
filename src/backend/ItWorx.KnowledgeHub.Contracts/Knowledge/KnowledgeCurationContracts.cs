namespace ItWorx.KnowledgeHub.Contracts.Knowledge;

public sealed record TagUsageResponse(string Tag, int ActivePageCount, int TrashedPageCount);

public sealed record TagListResponse(IReadOnlyList<TagUsageResponse> Items);

/// <param name="Kind"><c>rename</c> (also used to merge several labels into one) or
/// <c>remove</c>.</param>
public sealed record TagOperationRequest(string Kind, IReadOnlyList<string> SourceTags, string? TargetTag);

public sealed record TagOperationPreviewResponse(int AffectedPageCount, IReadOnlyList<string> SamplePageTitles);

public sealed record TagOperationResponse(Guid Id, int AffectedPageCount, IReadOnlyList<string> SamplePageTitles);

public sealed record TagOperationSummaryResponse(
    Guid Id,
    string Kind,
    IReadOnlyList<string> SourceTags,
    string? TargetTag,
    int AffectedPageCount,
    string? CreatedByName,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UndoneAt);

public sealed record TagOperationListResponse(IReadOnlyList<TagOperationSummaryResponse> Items);

public sealed record UndoTagOperationResponse(int RestoredPageCount, int SkippedPageCount);

public sealed record ReviewQueueItemResponse(
    Guid PageId,
    string Title,
    string Slug,
    string DocumentType,
    string? ParentTitle,
    DateTimeOffset UpdatedAt,
    long CurrentRevisionNumber,
    DateTimeOffset? ReviewedAt,
    long? ReviewedRevisionNumber);

public sealed record ReviewQueueResponse(IReadOnlyList<ReviewQueueItemResponse> Items, string? NextCursor);

/// <param name="DueAfterDays">Age after which a review of the current revision counts
/// as due.</param>
public sealed record ReviewSummaryResponse(int Never, int Outdated, int Due, int Current, int DueAfterDays);

/// <param name="RootPageId">The page whose branch (the page and all non-trashed pages below it) is changed.</param>
/// <param name="Kind"><c>set-status</c>, <c>add-labels</c> or <c>remove-labels</c>.</param>
/// <param name="Status">For <c>set-status</c>: <c>Draft</c>, <c>Active</c>, <c>NeedsReview</c>, <c>Deprecated</c> or <c>Archived</c>.</param>
/// <param name="Labels">For the label kinds: 1 to 10 labels.</param>
public sealed record BranchOperationRequest(Guid RootPageId, string Kind, string? Status, IReadOnlyList<string>? Labels);

/// <param name="BranchPageCount">Pages in the branch, root included.</param>
/// <param name="AffectedPageCount">Pages that would change.</param>
/// <param name="SkippedPageCount">Pages left unchanged because they already have the maximum number of labels.</param>
/// <param name="SamplePageTitles">Up to ten of the pages that would change, root first.</param>
public sealed record BranchOperationPreviewResponse(int BranchPageCount, int AffectedPageCount, int SkippedPageCount, IReadOnlyList<string> SamplePageTitles);

public sealed record BranchOperationResponse(Guid Id, int BranchPageCount, int AffectedPageCount, int SkippedPageCount, IReadOnlyList<string> SamplePageTitles);

public sealed record BranchOperationSummaryResponse(
    Guid Id,
    string Kind,
    Guid RootPageId,
    string RootTitle,
    string? Status,
    IReadOnlyList<string> Labels,
    int AffectedPageCount,
    int SkippedPageCount,
    string? CreatedByName,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UndoneAt);

public sealed record BranchOperationListResponse(IReadOnlyList<BranchOperationSummaryResponse> Items);

public sealed record UndoBranchOperationResponse(int RestoredPageCount, int SkippedPageCount);

namespace ItWorx.KnowledgeHub.Contracts.Knowledge;

/// <summary>Cursor-paginated; the tree never loads more than one bounded page of
/// children at a time, even at very large scale (docs/27-acceptance-matrix.md,
/// M2-A07).</summary>
public sealed record PageChildrenResponse(IReadOnlyList<PageSummary> Items, string? NextCursor);

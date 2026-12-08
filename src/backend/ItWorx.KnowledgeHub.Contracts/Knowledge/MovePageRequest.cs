namespace ItWorx.KnowledgeHub.Contracts.Knowledge;

/// <summary>
/// Moves a page to <see cref="NewParentPageId"/> (or keeps its current parent when
/// unchanged, for a same-parent reorder) and places it immediately after
/// <see cref="AfterSiblingId"/> — <see langword="null"/> means "first among its new
/// siblings".
/// </summary>
public sealed record MovePageRequest(Guid? NewParentPageId, Guid? AfterSiblingId);

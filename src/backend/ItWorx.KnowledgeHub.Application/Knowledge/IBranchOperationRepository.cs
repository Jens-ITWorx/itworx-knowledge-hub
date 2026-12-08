using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge;

public sealed record BranchOperationSummary(
    Guid Id,
    BranchOperationKind Kind,
    Guid RootPageId,
    string RootTitle,
    DocumentStatus? TargetStatus,
    IReadOnlyList<string> Labels,
    int AffectedPageCount,
    int SkippedPageCount,
    string? CreatedByName,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UndoneAt);

/// <summary>Persistence for operations on a page and its descendants (ADR-047).</summary>
public interface IBranchOperationRepository
{
    /// <summary>The page and all its non-trashed descendants, root first. Returns
    /// <see langword="null"/> when the page does not exist in the workspace, and stops at
    /// <paramref name="limit"/> + 1 pages so the caller can refuse an oversized branch.</summary>
    Task<IReadOnlyList<Page>?> FindBranchAsync(Guid workspaceId, Guid rootPageId, int limit, bool track, CancellationToken cancellationToken);

    Task<IReadOnlyList<Page>> FindPagesAsync(Guid workspaceId, IReadOnlyCollection<Guid> pageIds, CancellationToken cancellationToken);

    void Add(BranchOperation operation);

    void AddRevision(PageRevision revision);

    Task<BranchOperation?> FindOperationAsync(Guid workspaceId, Guid operationId, CancellationToken cancellationToken);

    Task<IReadOnlyList<BranchOperationSummary>> ListOperationsAsync(Guid workspaceId, int limit, CancellationToken cancellationToken);

    /// <summary>Saves the unit of work. Returns false when a page changed concurrently;
    /// nothing is saved in that case.</summary>
    Task<bool> SaveAsync(CancellationToken cancellationToken);
}

using ItWorx.KnowledgeHub.Domain.Decisions;

namespace ItWorx.KnowledgeHub.Application.Decisions;

public sealed record DecisionListPage(IReadOnlyList<DecisionRecord> Items, string? NextCursor);

/// <summary>Application-facing persistence port for Architecture Decision Records.
/// Concurrency uses the same <c>xmin</c>-as-opaque-ETag pattern as
/// <c>Knowledge.IPageRepository</c>.</summary>
public interface IDecisionRepository
{
    Task<DecisionRecord?> FindAsync(Guid decisionId, CancellationToken cancellationToken);

    Task<DecisionRecord?> FindByPageIdAsync(Guid pageId, CancellationToken cancellationToken);

    Task<string?> GetETagAsync(Guid decisionId, CancellationToken cancellationToken);

    Task<DecisionRecord?> FindForUpdateAsync(Guid decisionId, string expectedETag, CancellationToken cancellationToken);

    /// <summary>The next decision number to assign within the given scope (workspace,
    /// and project when not null) — computed as one more than the current maximum,
    /// inside the same transaction as the record's creation.</summary>
    Task<int> GetNextDecisionNumberAsync(Guid workspaceId, Guid? projectId, CancellationToken cancellationToken);

    Task<DecisionListPage> ListAsync(
        Guid workspaceId, Guid? projectId, string? status, string? cursor, int limit, CancellationToken cancellationToken);

    void Add(DecisionRecord decision);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

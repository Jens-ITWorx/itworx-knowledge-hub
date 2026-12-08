using ItWorx.KnowledgeHub.Domain.Runbooks;

namespace ItWorx.KnowledgeHub.Application.Runbooks;

public sealed record RunbookListPage(IReadOnlyList<RunbookProfile> Items, string? NextCursor);

/// <summary>Application-facing persistence port for runbook validation/risk profiles.
/// Concurrency uses the same <c>xmin</c>-as-opaque-ETag pattern as
/// <c>Knowledge.IPageRepository</c>.</summary>
public interface IRunbookRepository
{
    Task<RunbookProfile?> FindAsync(Guid runbookId, CancellationToken cancellationToken);

    Task<RunbookProfile?> FindByPageIdAsync(Guid pageId, CancellationToken cancellationToken);

    Task<string?> GetETagAsync(Guid runbookId, CancellationToken cancellationToken);

    Task<RunbookProfile?> FindForUpdateAsync(Guid runbookId, string expectedETag, CancellationToken cancellationToken);

    Task<RunbookListPage> ListAsync(
        Guid workspaceId, string? riskLevel, string? status, string? cursor, int limit, CancellationToken cancellationToken);

    void Add(RunbookProfile runbook);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

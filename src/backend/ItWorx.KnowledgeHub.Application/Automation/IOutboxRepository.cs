using ItWorx.KnowledgeHub.Domain.Automation;

namespace ItWorx.KnowledgeHub.Application.Automation;

/// <summary>
/// Stages an outbox row on the same unit-of-work (DbContext) as the calling use
/// case's own aggregate repository, so the eventual <c>SaveChangesAsync</c> call —
/// made by that aggregate repository, not this one — commits both atomically
/// (docs/24-mcp-readiness.md "Outbox events": "preserve transactionally correct event
/// records"). This port deliberately has no <c>SaveChangesAsync</c> of its own.
/// </summary>
public interface IOutboxRepository
{
    void Add(OutboxMessage message);

    /// <summary>For the outbox-recovery test and any future dispatcher: every
    /// not-yet-processed message, oldest first.</summary>
    Task<IReadOnlyList<OutboxMessage>> GetUnprocessedAsync(int limit, CancellationToken cancellationToken);
}

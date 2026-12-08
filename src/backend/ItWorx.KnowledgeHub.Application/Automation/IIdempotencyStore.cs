using ItWorx.KnowledgeHub.Domain.Automation;

namespace ItWorx.KnowledgeHub.Application.Automation;

public interface IIdempotencyStore
{
    Task<IdempotencyRecord?> FindAsync(Guid callerId, string key, CancellationToken cancellationToken);

    Task SaveAsync(IdempotencyRecord record, CancellationToken cancellationToken);
}

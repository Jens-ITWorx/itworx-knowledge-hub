using ItWorx.KnowledgeHub.Application.Automation;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Automation;

public sealed class IdempotencyStore(KnowledgeHubDbContext db) : IIdempotencyStore
{
    public Task<IdempotencyRecord?> FindAsync(Guid callerId, string key, CancellationToken cancellationToken) =>
        db.IdempotencyRecords.AsNoTracking()
            .FirstOrDefaultAsync(record => record.CallerId == callerId && record.Key == key, cancellationToken);

    public async Task SaveAsync(IdempotencyRecord record, CancellationToken cancellationToken)
    {
        db.IdempotencyRecords.Add(record);
        await db.SaveChangesAsync(cancellationToken);
    }
}

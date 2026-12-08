using ItWorx.KnowledgeHub.Application.Automation;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Automation;

public sealed class OutboxRepository(KnowledgeHubDbContext db) : IOutboxRepository
{
    public void Add(OutboxMessage message) => db.OutboxMessages.Add(message);

    public async Task<IReadOnlyList<OutboxMessage>> GetUnprocessedAsync(int limit, CancellationToken cancellationToken) =>
        await db.OutboxMessages.AsNoTracking()
            .Where(message => message.ProcessedAt == null)
            .OrderBy(message => message.AvailableAt)
            .ThenBy(message => message.Id)
            .Take(Math.Clamp(limit, 1, 500))
            .ToListAsync(cancellationToken);
}

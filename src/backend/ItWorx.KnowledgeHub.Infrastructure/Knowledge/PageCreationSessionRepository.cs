using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Knowledge;

public sealed class PageCreationSessionRepository(KnowledgeHubDbContext db) : IPageCreationSessionRepository
{
    public Task<PageCreationSession?> FindAsync(Guid workspaceId, Guid sessionId, CancellationToken cancellationToken) =>
        db.PageCreationSessions.FirstOrDefaultAsync(
            session => session.Id == sessionId && session.WorkspaceId == workspaceId, cancellationToken);

    public void Add(PageCreationSession session) => db.PageCreationSessions.Add(session);

    public async Task<IReadOnlyList<Guid>> FindExpiredOpenSessionIdsAsync(
        DateTimeOffset now, int batchSize, CancellationToken cancellationToken) =>
        await db.PageCreationSessions.AsNoTracking()
            .Where(session => session.Status == PageCreationSessionStatus.Open && session.ExpiresAt < now)
            .OrderBy(session => session.ExpiresAt)
            .Take(batchSize)
            .Select(session => session.Id)
            .ToListAsync(cancellationToken);

    public async Task<bool> TryClaimExpiredAsync(Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var updated = await db.PageCreationSessions
            .Where(session => session.Id == sessionId
                && session.Status == PageCreationSessionStatus.Open
                && session.ExpiresAt < now)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(session => session.Status, PageCreationSessionStatus.Discarded)
                    .SetProperty(session => session.ClosedAt, now),
                cancellationToken);

        return updated == 1;
    }

    public Task<int> CountOpenSessionsAsync(CancellationToken cancellationToken) =>
        db.PageCreationSessions.AsNoTracking()
            .CountAsync(session => session.Status == PageCreationSessionStatus.Open, cancellationToken);

    public Task<int> CountExpiredOpenSessionsAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        db.PageCreationSessions.AsNoTracking()
            .CountAsync(session => session.Status == PageCreationSessionStatus.Open && session.ExpiresAt < now, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

using ItWorx.KnowledgeHub.Application.Platform;
using ItWorx.KnowledgeHub.Domain.Platform;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ItWorx.KnowledgeHub.Infrastructure.Platform;

public sealed class UserPreferencesRepository(KnowledgeHubDbContext db) : IUserPreferencesRepository
{
    public Task<UserPreferences?> FindAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken) =>
        db.UserPreferences.SingleOrDefaultAsync(
            preferences => preferences.WorkspaceId == workspaceId && preferences.UserId == userId,
            cancellationToken);

    public void Add(UserPreferences preferences) => db.UserPreferences.Add(preferences);

    public async Task<bool> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Two requests may both observe missing preferences and attempt the first
            // version-1 insert. The primary-key winner remains authoritative.
            db.ChangeTracker.Clear();
            return false;
        }
    }
}

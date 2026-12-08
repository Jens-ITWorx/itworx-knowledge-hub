using ItWorx.KnowledgeHub.Domain.Platform;

namespace ItWorx.KnowledgeHub.Application.Platform;

public sealed record UserPreferencesSnapshot(UserPreferencesValues Values, int Version, bool IsDefault, DateTimeOffset? UpdatedAt);

public interface IUserPreferencesRepository
{
    Task<UserPreferences?> FindAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken);

    void Add(UserPreferences preferences);

    /// <summary>Returns false for an optimistic-concurrency or first-insert race.</summary>
    Task<bool> SaveChangesAsync(CancellationToken cancellationToken);
}

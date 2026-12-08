using ItWorx.KnowledgeHub.Domain.Platform;

namespace ItWorx.KnowledgeHub.Application.Platform;

public sealed record PlatformSettingsSnapshot(
    PlatformSettingsValues Values,
    int Version,
    bool IsDefault,
    DateTimeOffset? UpdatedAt);

public interface IPlatformSettingsReader
{
    Task<PlatformSettingsSnapshot> GetEffectiveAsync(CancellationToken cancellationToken);
}

public interface IPlatformSettingsRepository : IPlatformSettingsReader
{
    Task<PlatformSettings?> FindPersistedAsync(CancellationToken cancellationToken);

    void Add(PlatformSettings settings);

    /// <summary>Returns false for an optimistic-concurrency or singleton-insert race.</summary>
    Task<bool> SaveChangesAsync(CancellationToken cancellationToken);
}

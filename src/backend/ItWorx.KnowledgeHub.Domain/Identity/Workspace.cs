namespace ItWorx.KnowledgeHub.Domain.Identity;

/// <summary>
/// The first release exposes exactly one active workspace, but content and membership
/// rows still carry <see cref="Id"/> explicitly so authorization boundaries stay explicit
/// and multi-workspace support does not require a breaking schema change later.
/// </summary>
public sealed class Workspace
{
    // EF Core constructor binding.
    private Workspace(
        Guid id,
        string name,
        string slug,
        int settingsVersion,
        DateTimeOffset createdAt,
        DateTimeOffset? archivedAt)
    {
        Id = id;
        Name = name;
        Slug = slug;
        SettingsVersion = settingsVersion;
        CreatedAt = createdAt;
        ArchivedAt = archivedAt;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public string Slug { get; private set; }

    public int SettingsVersion { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    public bool IsArchived => ArchivedAt is not null;

    public static Workspace Create(WorkspaceName name, DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(name);

        return new Workspace(
            Guid.NewGuid(),
            name.Value,
            name.Slug,
            settingsVersion: 1,
            createdAt: createdAt,
            archivedAt: null);
    }
}

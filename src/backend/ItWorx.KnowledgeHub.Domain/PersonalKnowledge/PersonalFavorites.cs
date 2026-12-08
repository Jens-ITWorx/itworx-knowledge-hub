namespace ItWorx.KnowledgeHub.Domain.PersonalKnowledge;

public enum FavoriteMutationOutcome
{
    Changed,
    Unchanged,
    LimitReached
}

/// <summary>
/// One user's private set of favourite pages inside one workspace (M10-A05). The
/// collection row carries a monotonic <see cref="Version"/> that is exposed as the
/// collection ETag, so two concurrent writers can never silently lose each other's
/// change: the second writer's stale <c>If-Match</c> is rejected instead.
///
/// Favourites are personal navigation state, not content: adding or removing one never
/// creates a page revision and never touches the page's shared tags.
/// </summary>
public sealed class PersonalFavorites
{
    public const int MaximumItems = 200;

    private readonly List<FavoritePage> _items = [];

    private PersonalFavorites() { }

    private PersonalFavorites(Guid workspaceId, Guid userId, DateTimeOffset now)
    {
        WorkspaceId = workspaceId;
        UserId = userId;
        Version = 0;
        UpdatedAt = now;
    }

    public Guid WorkspaceId { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>0 means "never written"; every effective mutation increments it.</summary>
    public int Version { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<FavoritePage> Items => _items;

    public static PersonalFavorites Create(Guid workspaceId, Guid userId, DateTimeOffset now)
    {
        if (workspaceId == Guid.Empty || userId == Guid.Empty)
        {
            throw new ArgumentException("Workspace and user IDs are required.");
        }

        return new PersonalFavorites(workspaceId, userId, now);
    }

    public bool Contains(Guid pageId) => _items.Exists(item => item.PageId == pageId);

    public FavoriteMutationOutcome Add(Guid pageId, DateTimeOffset now)
    {
        if (pageId == Guid.Empty)
        {
            throw new ArgumentException("A page ID is required.", nameof(pageId));
        }

        if (Contains(pageId))
        {
            return FavoriteMutationOutcome.Unchanged;
        }

        if (_items.Count >= MaximumItems)
        {
            return FavoriteMutationOutcome.LimitReached;
        }

        _items.Add(FavoritePage.Create(WorkspaceId, UserId, pageId, now));
        Touch(now);
        return FavoriteMutationOutcome.Changed;
    }

    public FavoriteMutationOutcome Remove(Guid pageId, DateTimeOffset now)
    {
        var removed = _items.RemoveAll(item => item.PageId == pageId);
        if (removed == 0)
        {
            return FavoriteMutationOutcome.Unchanged;
        }

        Touch(now);
        return FavoriteMutationOutcome.Changed;
    }

    private void Touch(DateTimeOffset now)
    {
        Version = checked(Version + 1);
        UpdatedAt = now;
    }
}

/// <summary>A single favourite page inside a <see cref="PersonalFavorites"/>.</summary>
public sealed class FavoritePage
{
    private FavoritePage() { }

    private FavoritePage(Guid workspaceId, Guid userId, Guid pageId, DateTimeOffset favoritedAt)
    {
        WorkspaceId = workspaceId;
        UserId = userId;
        PageId = pageId;
        FavoritedAt = favoritedAt;
    }

    public Guid WorkspaceId { get; private set; }

    public Guid UserId { get; private set; }

    public Guid PageId { get; private set; }

    public DateTimeOffset FavoritedAt { get; private set; }

    internal static FavoritePage Create(Guid workspaceId, Guid userId, Guid pageId, DateTimeOffset now) =>
        new(workspaceId, userId, pageId, now);
}

/// <summary>
/// The latest time one user opened one page in one workspace. At most
/// <see cref="RetainedPerUser"/> rows are kept per user and workspace; older visits are
/// trimmed whenever a new visit is recorded.
/// </summary>
public sealed class RecentPageVisit
{
    public const int RetainedPerUser = 50;

    private RecentPageVisit() { }

    public Guid WorkspaceId { get; private set; }

    public Guid UserId { get; private set; }

    public Guid PageId { get; private set; }

    public DateTimeOffset VisitedAt { get; private set; }
}

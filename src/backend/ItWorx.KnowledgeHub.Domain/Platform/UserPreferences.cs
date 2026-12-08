namespace ItWorx.KnowledgeHub.Domain.Platform;

public sealed record UserPreferencesValues(
    string Theme,
    string Density,
    bool PrimaryNavigationCollapsed,
    bool ContextPanelOpen,
    IReadOnlyList<string> NavigationOrder,
    IReadOnlyList<string> DashboardWidgetOrder,
    IReadOnlyList<string> HiddenDashboardWidgets,
    string DefaultLandingPage,
    string CatalogView,
    int ContextPanelWidth,
    int NavigationWidth);

/// <summary>Workspace-scoped presentation preferences for one interactive user.</summary>
public sealed class UserPreferences
{
    private UserPreferences() { }

    private UserPreferences(Guid workspaceId, Guid userId, UserPreferencesValues values, DateTimeOffset now)
    {
        WorkspaceId = workspaceId;
        UserId = userId;
        Apply(values);
        Version = 1;
        UpdatedAt = now;
    }

    public Guid WorkspaceId { get; private set; }

    public Guid UserId { get; private set; }

    public string Theme { get; private set; } = "system";

    public string Density { get; private set; } = "comfortable";

    public bool PrimaryNavigationCollapsed { get; private set; }

    public bool ContextPanelOpen { get; private set; }

    public string[] NavigationOrder { get; private set; } = [];

    public string[] DashboardWidgetOrder { get; private set; } = [];

    public string[] HiddenDashboardWidgets { get; private set; } = [];

    public string DefaultLandingPage { get; private set; } = "/";

    public string CatalogView { get; private set; } = "list";

    public int ContextPanelWidth { get; private set; } = 304;

    public int NavigationWidth { get; private set; } = 224;

    /// <summary>Monotonic strong ETag for this preference row.</summary>
    public int Version { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static UserPreferences Create(Guid workspaceId, Guid userId, UserPreferencesValues values, DateTimeOffset now)
    {
        if (workspaceId == Guid.Empty || userId == Guid.Empty)
        {
            throw new ArgumentException("Workspace and user IDs are required.");
        }

        ArgumentNullException.ThrowIfNull(values);
        return new UserPreferences(workspaceId, userId, values, now);
    }

    public UserPreferencesValues ToValues() => new(
        Theme,
        Density,
        PrimaryNavigationCollapsed,
        ContextPanelOpen,
        NavigationOrder.ToArray(),
        DashboardWidgetOrder.ToArray(),
        HiddenDashboardWidgets.ToArray(),
        DefaultLandingPage,
        CatalogView,
        ContextPanelWidth,
        NavigationWidth);

    public void Replace(UserPreferencesValues values, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(values);
        Apply(values);
        Version = checked(Version + 1);
        UpdatedAt = now;
    }

    private void Apply(UserPreferencesValues values)
    {
        Theme = values.Theme;
        Density = values.Density;
        PrimaryNavigationCollapsed = values.PrimaryNavigationCollapsed;
        ContextPanelOpen = values.ContextPanelOpen;
        NavigationOrder = values.NavigationOrder.ToArray();
        DashboardWidgetOrder = values.DashboardWidgetOrder.ToArray();
        HiddenDashboardWidgets = values.HiddenDashboardWidgets.ToArray();
        DefaultLandingPage = values.DefaultLandingPage;
        CatalogView = values.CatalogView;
        ContextPanelWidth = values.ContextPanelWidth;
        NavigationWidth = values.NavigationWidth;
    }
}

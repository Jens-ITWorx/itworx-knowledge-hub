namespace ItWorx.KnowledgeHub.Contracts.Platform;

public sealed record UserPreferencesRequest(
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
    int NavigationWidth,
    int? KnowledgeTreeWidth = null);

public sealed record UserPreferencesResponse(
    int SchemaVersion,
    string ETag,
    bool IsDefault,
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
    int NavigationWidth,
    int KnowledgeTreeWidth,
    DateTimeOffset? UpdatedAt);

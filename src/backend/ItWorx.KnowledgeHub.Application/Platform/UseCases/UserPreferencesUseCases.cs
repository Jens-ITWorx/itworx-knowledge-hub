using ItWorx.KnowledgeHub.Domain.Platform;

namespace ItWorx.KnowledgeHub.Application.Platform.UseCases;

public static class UserPreferencesDefaults
{
    public static readonly UserPreferencesValues Values = new(
        "system",
        "comfortable",
        PrimaryNavigationCollapsed: false,
        ContextPanelOpen: false,
        NavigationOrder: ["/", "/infrastructure", "/infrastructure/services", "/projects", "/runbooks", "/knowledge", "/activity", "/search"],
        DashboardWidgetOrder: ["attention", "server", "projects", "activity", "runbooks", "favorites", "quick-actions"],
        HiddenDashboardWidgets: [],
        DefaultLandingPage: "/",
        CatalogView: "list",
        ContextPanelWidth: 304,
        NavigationWidth: 224,
        KnowledgeTreeWidth: 340);
}

public sealed class GetUserPreferencesUseCase(IUserPreferencesRepository preferences)
{
    public async Task<UserPreferencesSnapshot> ExecuteAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken)
    {
        var current = await preferences.FindAsync(workspaceId, userId, cancellationToken);
        return current is null
            ? new UserPreferencesSnapshot(UserPreferencesDefaults.Values, 0, IsDefault: true, UpdatedAt: null)
            : new UserPreferencesSnapshot(current.ToValues(), current.Version, IsDefault: false, current.UpdatedAt);
    }
}

public sealed record UpdateUserPreferencesCommand(
    Guid WorkspaceId,
    Guid UserId,
    int ExpectedVersion,
    UserPreferencesValues Values);

public enum UpdateUserPreferencesStatus { Success, PreconditionFailed, ValidationFailed }

public sealed record UpdateUserPreferencesResult(
    UpdateUserPreferencesStatus Status,
    UserPreferencesSnapshot? Snapshot,
    IReadOnlyList<string> Errors)
{
    public static UpdateUserPreferencesResult Failure(UpdateUserPreferencesStatus status, params string[] errors) =>
        new(status, null, errors);
}

/// <summary>Validates complete user preference replacements and commits by ETag.</summary>
public sealed class UpdateUserPreferencesUseCase(
    IUserPreferencesRepository preferences,
    TimeProvider timeProvider)
{
    private static readonly HashSet<string> NavigationRoutes = new(StringComparer.Ordinal)
    {
        "/", "/infrastructure", "/infrastructure/services", "/infrastructure/storage", "/projects",
        "/runbooks", "/knowledge", "/activity", "/search", "/settings"
    };

    private static readonly HashSet<string> LandingRoutes = new(StringComparer.Ordinal)
    {
        "/", "/infrastructure", "/infrastructure/services", "/projects", "/knowledge"
    };

    private static readonly HashSet<string> DashboardWidgets = new(StringComparer.Ordinal)
    {
        "attention", "server", "projects", "activity", "runbooks", "favorites", "quick-actions"
    };

    public async Task<UpdateUserPreferencesResult> ExecuteAsync(
        UpdateUserPreferencesCommand command,
        CancellationToken cancellationToken)
    {
        if (command.Values is null)
        {
            return new(UpdateUserPreferencesStatus.ValidationFailed, null, ["Voorkeuren ontbreken."]);
        }

        var current = await preferences.FindAsync(command.WorkspaceId, command.UserId, cancellationToken);

        // A client that predates the knowledge-tree width keeps the stored value.
        var values = command.Values.KnowledgeTreeWidth == UserPreferencesValues.UnspecifiedWidth
            ? command.Values with { KnowledgeTreeWidth = current?.KnowledgeTreeWidth ?? UserPreferencesDefaults.Values.KnowledgeTreeWidth }
            : command.Values;
        var errors = Validate(values);
        if (errors.Count > 0)
        {
            return new(UpdateUserPreferencesStatus.ValidationFailed, null, errors);
        }
        if (current is null)
        {
            if (command.ExpectedVersion != 0)
            {
                return UpdateUserPreferencesResult.Failure(UpdateUserPreferencesStatus.PreconditionFailed);
            }

            current = UserPreferences.Create(command.WorkspaceId, command.UserId, values, timeProvider.GetUtcNow());
            preferences.Add(current);
        }
        else
        {
            if (current.Version != command.ExpectedVersion)
            {
                return UpdateUserPreferencesResult.Failure(UpdateUserPreferencesStatus.PreconditionFailed);
            }

            current.Replace(values, timeProvider.GetUtcNow());
        }

        if (!await preferences.SaveChangesAsync(cancellationToken))
        {
            return UpdateUserPreferencesResult.Failure(UpdateUserPreferencesStatus.PreconditionFailed);
        }

        return new(
            UpdateUserPreferencesStatus.Success,
            new UserPreferencesSnapshot(current.ToValues(), current.Version, IsDefault: false, current.UpdatedAt),
            []);
    }

    private static List<string> Validate(UserPreferencesValues? values)
    {
        var errors = new List<string>();
        if (values is null)
        {
            errors.Add("Voorkeuren ontbreken.");
            return errors;
        }

        if (values.Theme is not ("system" or "light" or "dark")) errors.Add("Ongeldig thema.");
        if (values.Density is not ("comfortable" or "compact")) errors.Add("Ongeldige datadichtheid.");
        if (values.CatalogView is not ("list" or "grid")) errors.Add("Ongeldige catalogusweergave.");
        if (!LandingRoutes.Contains(values.DefaultLandingPage ?? string.Empty)) errors.Add("Ongeldige standaardlandingspagina.");
        ValidateList(values.NavigationOrder, NavigationRoutes, "navigatie", errors);
        ValidateList(values.DashboardWidgetOrder, DashboardWidgets, "dashboardwidgets", errors);
        ValidateList(values.HiddenDashboardWidgets, DashboardWidgets, "verborgen dashboardwidgets", errors);
        if (values.HiddenDashboardWidgets is not null
            && values.DashboardWidgetOrder is not null
            && values.HiddenDashboardWidgets.Except(values.DashboardWidgetOrder, StringComparer.Ordinal).Any())
        {
            errors.Add("Verborgen widgets moeten in de widgetvolgorde voorkomen.");
        }
        if (values.ContextPanelWidth is < 256 or > 440) errors.Add("De contextpaneelbreedte moet tussen 256 en 440 pixels liggen.");
        if (values.NavigationWidth is < 192 or > 320) errors.Add("De navigatiebreedte moet tussen 192 en 320 pixels liggen.");
        if (values.KnowledgeTreeWidth is < 260 or > 500) errors.Add("De breedte van de kennisboom moet tussen 260 en 500 pixels liggen.");
        return errors;
    }

    private static void ValidateList(IReadOnlyList<string>? values, HashSet<string> allowed, string label, List<string> errors)
    {
        if (values is null || values.Count > allowed.Count || values.Any(value => !allowed.Contains(value))
            || values.Distinct(StringComparer.Ordinal).Count() != values.Count)
        {
            errors.Add($"De lijst met {label} bevat onbekende of dubbele waarden.");
        }
    }
}

using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;
using ItWorx.KnowledgeHub.IntegrationTests.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ItWorx.KnowledgeHub.IntegrationTests.Platform;

[Collection(PostgresTestGroup.Name)]
public sealed class KnowledgeTreeWidthMigrationTests(PostgresContainerFixture postgres)
{
    private const string PreviousSchema = "20261022002459_AddPersonalNavigation";

    [Fact]
    public async Task Existing_preferences_get_the_340_pixel_default_and_keep_their_other_values()
    {
        // Disposable database only; an operator rollback after use restores a backup.
        await using var target = await RestoreTargetDatabase.CreateAsync(postgres);
        var options = new DbContextOptionsBuilder<KnowledgeHubDbContext>()
            .UseNpgsql(target.ConnectionString)
            .UseSnakeCaseNamingConvention().Options;
        await using var db = new KnowledgeHubDbContext(options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(PreviousSchema);

        var now = DateTimeOffset.UtcNow;
        var workspace = Workspace.Create(WorkspaceName.Create("Voorkeuren"), now);
        db.Workspaces.Add(workspace);
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            DisplayName = "Lezer",
            UserName = "lezer@itworx.test",
            Email = "lezer@itworx.test",
            NormalizedUserName = "LEZER@ITWORX.TEST",
            NormalizedEmail = "LEZER@ITWORX.TEST",
            SecurityStamp = Guid.NewGuid().ToString(),
            ConcurrencyStamp = Guid.NewGuid().ToString(),
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        // The previous schema has no knowledge_tree_width column, so insert the row as
        // that release would have.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO user_preferences (workspace_id, user_id, theme, density, primary_navigation_collapsed,
                context_panel_open, navigation_order, dashboard_widget_order, hidden_dashboard_widgets,
                default_landing_page, catalog_view, context_panel_width, navigation_width, version, updated_at)
            VALUES ({workspace.Id}, {user.Id}, 'dark', 'compact', false, true, ARRAY['/knowledge'], ARRAY['projects'],
                ARRAY[]::text[], '/knowledge', 'grid', 400, 300, 7, {now})
            """);

        await migrator.MigrateAsync();
        db.ChangeTracker.Clear();

        var upgraded = await db.UserPreferences.AsNoTracking().SingleAsync();
        Assert.Equal(340, upgraded.KnowledgeTreeWidth);
        Assert.Equal("dark", upgraded.Theme);
        Assert.Equal(400, upgraded.ContextPanelWidth);
        Assert.Equal(300, upgraded.NavigationWidth);
        Assert.Equal(7, upgraded.Version);

        await migrator.MigrateAsync(PreviousSchema);
        await migrator.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }
}

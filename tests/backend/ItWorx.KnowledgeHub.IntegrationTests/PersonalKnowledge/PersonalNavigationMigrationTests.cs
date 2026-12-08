using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;
using ItWorx.KnowledgeHub.IntegrationTests.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ItWorx.KnowledgeHub.IntegrationTests.PersonalKnowledge;

[Collection(PostgresTestGroup.Name)]
public sealed class PersonalNavigationMigrationTests(PostgresContainerFixture postgres)
{
    private const string PreviousSchema = "20261002095318_AddBackgroundJobs";

    [Fact]
    public async Task Upgrade_preserves_pages_and_shared_tags_and_starts_with_empty_personal_navigation()
    {
        // Only this disposable database is ever downgraded. An operator rollback after
        // real use restores a pre-upgrade backup instead (docs/18-backup-restore.md).
        await using var target = await RestoreTargetDatabase.CreateAsync(postgres);
        var options = new DbContextOptionsBuilder<KnowledgeHubDbContext>()
            .UseNpgsql(target.ConnectionString)
            .UseSnakeCaseNamingConvention().Options;
        await using var db = new KnowledgeHubDbContext(options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(PreviousSchema);

        var now = DateTimeOffset.UtcNow;
        var workspace = Workspace.Create(WorkspaceName.Create("Bestaande kennis"), now);
        db.Workspaces.Add(workspace);
        var page = Page.Create(
            workspace.Id, null, SortKey.First(), PageTitle.Create("Gedeelde favoriet"),
            DocumentType.WikiPage, "Bestaande inhoud.", Guid.NewGuid(), now);
        page.ReplaceTags(["favorite", "netwerk"]);
        await db.SaveChangesAsync();
        // Written with the column set of that schema version; the current EF model also
        // maps later columns (content-review metadata) that do not exist there yet.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO pages (id, workspace_id, sort_key, title, slug, markdown, document_type, document_status,
                current_revision_number, content_hash, created_by, updated_by, created_at, updated_at, published_at, tags)
            VALUES ({page.Id}, {page.WorkspaceId}, {page.SortKeyValue}, {page.TitleValue}, {page.SlugValue},
                {page.Markdown}, {(short)page.DocumentType}, {(short)page.DocumentStatus}, {page.CurrentRevisionNumber},
                {page.ContentHash}, {page.CreatedBy}, {page.UpdatedBy}, {page.CreatedAt}, {page.UpdatedAt},
                {page.PublishedAt}, {page.TagsValue})
            """);

        await migrator.MigrateAsync();
        db.ChangeTracker.Clear();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var upgraded = await db.Pages.AsNoTracking().SingleAsync();
        Assert.Equal("Bestaande inhoud.", upgraded.Markdown);
        Assert.Equal(["favorite", "netwerk"], upgraded.Tags);
        // Shared historical favourite tags have no known owner; they are never copied
        // into anyone's personal favourites by the migration.
        Assert.Empty(await db.PersonalFavorites.ToListAsync());
        Assert.Empty(await db.FavoritePages.ToListAsync());
        Assert.Empty(await db.RecentPageVisits.ToListAsync());

        await migrator.MigrateAsync(PreviousSchema);
        // The downgraded schema predates later page columns, so check with plain SQL.
        Assert.Equal([page.Id], await db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM pages").ToListAsync());
        await migrator.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Equal(["favorite", "netwerk"], (await db.Pages.AsNoTracking().SingleAsync()).Tags);
    }
}

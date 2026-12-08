using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;
using ItWorx.KnowledgeHub.IntegrationTests.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ItWorx.KnowledgeHub.IntegrationTests.Knowledge;

/// <summary>M12: the label-operation tables are additive. Upgrading leaves existing pages
/// and their labels untouched, and rolling back removes only the new tables.</summary>
[Collection(PostgresTestGroup.Name)]
public sealed class TagOperationsMigrationTests(PostgresContainerFixture postgres)
{
    [Fact]
    public async Task Upgrade_and_rollback_keep_existing_pages_and_labels_intact()
    {
        await using var target = await RestoreTargetDatabase.CreateAsync(postgres);
        var options = new DbContextOptionsBuilder<KnowledgeHubDbContext>()
            .UseNpgsql(target.ConnectionString)
            .UseSnakeCaseNamingConvention().Options;
        await using var db = new KnowledgeHubDbContext(options);
        var migrator = db.GetService<IMigrator>();
        const string previous = "20261022112311_AddPageReviewMetadata";
        await migrator.MigrateAsync(previous);

        var now = DateTimeOffset.UtcNow;
        var workspace = Workspace.Create(WorkspaceName.Create("Bestaand"), now);
        db.Workspaces.Add(workspace);
        await db.SaveChangesAsync();
        var pageId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO pages (id, workspace_id, parent_page_id, sort_key, title, slug, markdown, document_type,
                document_status, current_revision_number, content_hash, created_at, updated_at, tags)
            VALUES ({pageId}, {workspace.Id}, NULL, '000000001000', 'Bestaande pagina', 'bestaande-pagina',
                'Bestaande inhoud.', 0, 1, 2, 'hash', {now}, {now}, ARRAY['Linux','School']::text[])
            """);

        await migrator.MigrateAsync();
        Assert.Equal(0, await db.TagOperations.CountAsync());
        Assert.Equal(0, await db.TagOperationItems.CountAsync());
        Assert.Equal("Linux,School", await LabelsAsync(db, pageId));

        await migrator.MigrateAsync(previous);
        Assert.False(await TableExistsAsync(db, "tag_operations"));
        Assert.False(await TableExistsAsync(db, "tag_operation_items"));
        Assert.Equal("Linux,School", await LabelsAsync(db, pageId));

        await migrator.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    private static Task<bool> TableExistsAsync(KnowledgeHubDbContext db, string table) =>
        db.Database.SqlQuery<bool>($"SELECT to_regclass({table}) IS NOT NULL AS \"Value\"").SingleAsync();

    private static Task<string> LabelsAsync(KnowledgeHubDbContext db, Guid pageId) =>
        db.Database.SqlQuery<string>($"SELECT array_to_string(tags, ',') AS \"Value\" FROM pages WHERE id = {pageId}").SingleAsync();
}

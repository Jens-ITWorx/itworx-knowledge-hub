using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;
using ItWorx.KnowledgeHub.IntegrationTests.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ItWorx.KnowledgeHub.IntegrationTests.Sources;

/// <summary>M13: the Gitea source tables are additive; existing pages are untouched by
/// upgrade and rollback.</summary>
[Collection(PostgresTestGroup.Name)]
public sealed class GitDocumentSourcesMigrationTests(PostgresContainerFixture postgres)
{
    [Fact]
    public async Task Upgrade_and_rollback_leave_existing_pages_intact()
    {
        await using var target = await RestoreTargetDatabase.CreateAsync(postgres);
        var options = new DbContextOptionsBuilder<KnowledgeHubDbContext>()
            .UseNpgsql(target.ConnectionString)
            .UseSnakeCaseNamingConvention().Options;
        await using var db = new KnowledgeHubDbContext(options);
        var migrator = db.GetService<IMigrator>();
        const string previous = "20261026170935_AddTagOperations";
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
                'Bestaande inhoud.', 0, 1, 4, 'hash', {now}, {now}, ARRAY['Linux']::text[])
            """);

        await migrator.MigrateAsync();
        Assert.Equal(0, await db.GitDocumentSources.CountAsync());
        Assert.Equal(0, await db.GitDocumentLinks.CountAsync());
        Assert.Equal("Bestaande inhoud.|4", await PageAsync(db, pageId));

        await migrator.MigrateAsync(previous);
        Assert.False(await db.Database.SqlQuery<bool>($"SELECT to_regclass('git_document_sources') IS NOT NULL AS \"Value\"").SingleAsync());
        Assert.False(await db.Database.SqlQuery<bool>($"SELECT to_regclass('git_document_links') IS NOT NULL AS \"Value\"").SingleAsync());
        Assert.Equal("Bestaande inhoud.|4", await PageAsync(db, pageId));

        await migrator.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    private static Task<string> PageAsync(KnowledgeHubDbContext db, Guid pageId) =>
        db.Database.SqlQuery<string>($"SELECT markdown || '|' || current_revision_number AS \"Value\" FROM pages WHERE id = {pageId}").SingleAsync();
}

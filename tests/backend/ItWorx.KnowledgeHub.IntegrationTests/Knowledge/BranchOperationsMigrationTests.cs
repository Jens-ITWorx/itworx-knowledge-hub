using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;
using ItWorx.KnowledgeHub.IntegrationTests.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ItWorx.KnowledgeHub.IntegrationTests.Knowledge;

/// <summary>ADR-047: the branch-operation tables and the sync failure counter are additive.
/// Upgrading leaves pages and Gitea sources untouched (existing sources start at zero
/// failures), and rolling back removes only what this migration added.</summary>
[Collection(PostgresTestGroup.Name)]
public sealed class BranchOperationsMigrationTests(PostgresContainerFixture postgres)
{
    [Fact]
    public async Task Upgrade_and_rollback_keep_pages_and_sources_intact()
    {
        await using var target = await RestoreTargetDatabase.CreateAsync(postgres);
        var options = new DbContextOptionsBuilder<KnowledgeHubDbContext>()
            .UseNpgsql(target.ConnectionString)
            .UseSnakeCaseNamingConvention().Options;
        await using var db = new KnowledgeHubDbContext(options);
        var migrator = db.GetService<IMigrator>();
        const string previous = "20261026192727_AddGitDocumentSources";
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
                'Bestaande inhoud.', 0, 0, 1, 'hash', {now}, {now}, ARRAY['Linux']::text[])
            """);

        await migrator.MigrateAsync();
        Assert.Equal(0, await db.BranchOperations.CountAsync());
        Assert.Equal(0, await db.BranchOperationItems.CountAsync());
        Assert.True(await ColumnExistsAsync(db, "git_document_sources", "consecutive_failures"));
        Assert.Equal("0|Linux", await PageAsync(db, pageId));

        await migrator.MigrateAsync(previous);
        Assert.False(await TableExistsAsync(db, "branch_operations"));
        Assert.False(await TableExistsAsync(db, "branch_operation_items"));
        Assert.False(await ColumnExistsAsync(db, "git_document_sources", "consecutive_failures"));
        Assert.Equal("0|Linux", await PageAsync(db, pageId));

        await migrator.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    private static Task<bool> TableExistsAsync(KnowledgeHubDbContext db, string table) =>
        db.Database.SqlQuery<bool>($"SELECT to_regclass({table}) IS NOT NULL AS \"Value\"").SingleAsync();

    private static Task<bool> ColumnExistsAsync(KnowledgeHubDbContext db, string table, string column) =>
        db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = {table} AND column_name = {column}) AS "Value"
            """).SingleAsync();

    private static Task<string> PageAsync(KnowledgeHubDbContext db, Guid pageId) =>
        db.Database.SqlQuery<string>($"SELECT document_status::text || '|' || array_to_string(tags, ',') AS \"Value\" FROM pages WHERE id = {pageId}").SingleAsync();
}

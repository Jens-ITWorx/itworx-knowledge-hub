using System.Net.Http.Json;
using ItWorx.KnowledgeHub.Contracts.UnifiedSearch;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using ItWorx.KnowledgeHub.Infrastructure.UnifiedSearch;
using ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ItWorx.KnowledgeHub.IntegrationTests.UnifiedSearch;

/// <summary>
/// M10-A03: knowledge results carry a bounded root-to-parent path so equally named
/// documents can be told apart, without exposing trashed or foreign ancestors and
/// without looping on a corrupt parent cycle.
/// </summary>
[Collection(PostgresTestGroup.Name)]
public sealed class UnifiedSearchPathTests(PostgresContainerFixture postgres) : OwnerSetupTestBase(postgres)
{
    private sealed record Seed(Guid WorkspaceId, Guid OwnerId);

    private async Task<HttpClient> OwnerAsync()
    {
        var client = Factory.CreateClient();
        await SetupHelper.LoginAsync(client, OwnerEmail, OwnerPassword);
        return client;
    }

    private async Task<(KnowledgeHubDbContext Db, IServiceScope Scope, Seed Seed)> DbAsync()
    {
        var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
        var workspaceId = await db.Workspaces.Select(workspace => workspace.Id).SingleAsync();
        var ownerId = await db.Users.Select(user => user.Id).SingleAsync();
        return (db, scope, new Seed(workspaceId, ownerId));
    }

    private static Page AddPage(KnowledgeHubDbContext db, Seed seed, Guid? parentId, string title, string body = "Gewone inhoud.")
    {
        var page = Page.Create(seed.WorkspaceId, parentId, SortKey.First(), PageTitle.Create(title), DocumentType.WikiPage,
            body, seed.OwnerId, DateTimeOffset.UtcNow);
        db.Pages.Add(page);
        return page;
    }

    private static async Task<UnifiedSearchResponse> SearchAsync(HttpClient client, string query)
    {
        var response = await client.GetFromJsonAsync<UnifiedSearchResponse>($"/api/v1/unified-search?q={Uri.EscapeDataString(query)}&kind=knowledge&limit=50");
        Assert.NotNull(response);
        return response;
    }

    [Fact]
    public async Task Equally_named_documents_get_their_own_root_to_parent_path()
    {
        using var owner = await OwnerAsync();
        var (db, scope, seed) = await DbAsync();
        using (scope)
        {
            var school = AddPage(db, seed, null, "School");
            var networks = AddPage(db, seed, school.Id, "Netwerken");
            var homelab = AddPage(db, seed, null, "Homelab");
            var first = AddPage(db, seed, networks.Id, "Overzicht vlan", "Pathneedle in school.");
            var second = AddPage(db, seed, homelab.Id, "Overzicht vlan", "Pathneedle thuis.");
            var root = AddPage(db, seed, null, "Pathneedle root", "Pathneedle bovenaan.");
            await db.SaveChangesAsync();

            var result = await SearchAsync(owner, "pathneedle");

            Assert.Equal(["School", "Netwerken"], result.Items.Single(item => item.Id == first.Id).Path);
            Assert.Equal(["Homelab"], result.Items.Single(item => item.Id == second.Id).Path);
            var rootItem = result.Items.Single(item => item.Id == root.Id);
            Assert.Empty(rootItem.Path!);
            Assert.False(rootItem.PathTruncated);
            Assert.All(result.Items, item => Assert.False(item.PathTruncated));
        }
    }

    [Fact]
    public async Task A_trashed_or_foreign_ancestor_is_never_exposed_and_marks_the_path_truncated()
    {
        using var owner = await OwnerAsync();
        var (db, scope, seed) = await DbAsync();
        using (scope)
        {
            var archive = AddPage(db, seed, null, "Geheim archief");
            var middle = AddPage(db, seed, archive.Id, "Tussenlaag");
            var underTrash = AddPage(db, seed, middle.Id, "Trashneedle document", "Trashneedle.");
            var foreignWorkspace = Workspace.Create(WorkspaceName.Create("Vreemd"), DateTimeOffset.UtcNow);
            db.Workspaces.Add(foreignWorkspace);
            var foreignParent = Page.Create(foreignWorkspace.Id, null, SortKey.First(), PageTitle.Create("Vreemde ouder"),
                DocumentType.WikiPage, "Niet zichtbaar.", seed.OwnerId, DateTimeOffset.UtcNow);
            db.Pages.Add(foreignParent);
            var underForeign = AddPage(db, seed, null, "Foreignneedle document", "Foreignneedle.");
            await db.SaveChangesAsync();
            archive.Trash(seed.OwnerId, DateTimeOffset.UtcNow, TimeSpan.FromDays(30));
            await db.SaveChangesAsync();
            // Simulates corrupt data: a parent link that crosses workspaces.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE pages SET parent_page_id = {foreignParent.Id} WHERE id = {underForeign.Id}");

            var trashed = (await SearchAsync(owner, "trashneedle")).Items.Single(item => item.Id == underTrash.Id);
            var foreign = (await SearchAsync(owner, "foreignneedle")).Items.Single(item => item.Id == underForeign.Id);

            Assert.Equal(["Tussenlaag"], trashed.Path);
            Assert.True(trashed.PathTruncated);
            Assert.Empty(foreign.Path!);
            Assert.True(foreign.PathTruncated);
            var json = await (await owner.GetAsync("/api/v1/unified-search?q=foreignneedle&kind=knowledge")).Content.ReadAsStringAsync();
            Assert.DoesNotContain("Vreemde ouder", json, StringComparison.Ordinal);
            Assert.DoesNotContain("Geheim archief", (await (await owner.GetAsync("/api/v1/unified-search?q=trashneedle")).Content.ReadAsStringAsync()), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_corrupt_parent_cycle_and_a_very_deep_chain_end_within_the_bound()
    {
        using var owner = await OwnerAsync();
        var (db, scope, seed) = await DbAsync();
        using (scope)
        {
            var loopA = AddPage(db, seed, null, "Lus A");
            var loopB = AddPage(db, seed, loopA.Id, "Lus B");
            var inCycle = AddPage(db, seed, loopB.Id, "Cycleneedle document", "Cycleneedle.");
            Guid? parent = null;
            for (var level = 0; level < UnifiedSearchRepository.MaxPathDepth + 5; level++)
            {
                parent = AddPage(db, seed, parent, $"Niveau {level:D2}").Id;
            }

            var deep = AddPage(db, seed, parent, "Deepneedle document", "Deepneedle.");
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE pages SET parent_page_id = {loopB.Id} WHERE id = {loopA.Id}");

            var cycle = (await SearchAsync(owner, "cycleneedle")).Items.Single(item => item.Id == inCycle.Id);
            var deepItem = (await SearchAsync(owner, "deepneedle")).Items.Single(item => item.Id == deep.Id);

            Assert.Equal(["Lus A", "Lus B"], cycle.Path);
            Assert.True(cycle.PathTruncated);
            Assert.Equal(UnifiedSearchRepository.MaxPathDepth, deepItem.Path!.Count);
            Assert.Equal($"Niveau {UnifiedSearchRepository.MaxPathDepth + 4:D2}", deepItem.Path[^1]);
            Assert.True(deepItem.PathTruncated);
        }
    }

    [Fact]
    public async Task Other_result_kinds_carry_no_path_and_script_like_queries_are_returned_as_plain_data()
    {
        using var owner = await OwnerAsync();
        var (db, scope, seed) = await DbAsync();
        using (scope)
        {
            AddPage(db, seed, null, "Scriptneedle <script>alert(1)</script>", "Scriptneedle <img src=x onerror=alert(1)>.");
            await db.SaveChangesAsync();

            var response = await owner.GetAsync("/api/v1/unified-search?q=scriptneedle");
            var body = await response.Content.ReadFromJsonAsync<UnifiedSearchResponse>();

            Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
            var item = Assert.Single(body!.Items);
            Assert.Equal("Scriptneedle <script>alert(1)</script>", item.Title);
            Assert.Contains("**Scriptneedle**", item.Snippet, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(item.Path!);
        }
    }
}

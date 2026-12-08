using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ItWorx.KnowledgeHub.Contracts.Admin;
using ItWorx.KnowledgeHub.Contracts.Automation;
using ItWorx.KnowledgeHub.Contracts.Knowledge;
using ItWorx.KnowledgeHub.Contracts.PersonalKnowledge;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ItWorx.KnowledgeHub.IntegrationTests.PersonalKnowledge;

/// <summary>
/// M10-A05: favourites and recent visits are personal, persisted per user and
/// workspace in PostgreSQL, re-check page readability on every read and write, and
/// never touch page content, tags or revisions.
/// </summary>
[Collection(PostgresTestGroup.Name)]
public sealed class PersonalNavigationApiTests(PostgresContainerFixture postgres) : OwnerSetupTestBase(postgres)
{
    private const string ReaderPassword = "reader-strong-password";

    private async Task<HttpClient> LoggedInClientAsync(string email, string password)
    {
        var client = Factory.CreateClient();
        using var login = await SetupHelper.LoginAsync(client, email, password);
        Assert.True(login.IsSuccessStatusCode, $"Login failed: {login.StatusCode}");
        return client;
    }

    private Task<HttpClient> OwnerAsync() => LoggedInClientAsync(OwnerEmail, OwnerPassword);

    private async Task<HttpClient> ReaderAsync(HttpClient owner, string email)
    {
        using var created = await SetupHelper.PostWithCsrfAsync(
            owner, "/api/v1/admin/users", new CreateUserRequest("Lezer", email, ReaderPassword, "Reader"));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        return await LoggedInClientAsync(email, ReaderPassword);
    }

    private static async Task<PageDetail> CreatePageAsync(HttpClient client, string title)
    {
        using var response = await SetupHelper.PostWithCsrfAsync(
            client, "/api/v1/pages", new CreatePageRequest(null, title, "WikiPage", "Inhoud.", null, ["bestaand-label"]));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<PageDetail>();
        Assert.NotNull(page);
        return page;
    }

    private static async Task<FavoritesResponse> GetFavoritesAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/me/favorites");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<FavoritesResponse>();
        Assert.NotNull(body);
        Assert.Equal($"\"{body.ETag}\"", response.Headers.ETag?.Tag);
        return body;
    }

    private static async Task<HttpResponseMessage> PutFavoriteAsync(HttpClient client, Guid pageId, string? etag) =>
        await SetupHelper.PutWithCsrfAsync(client, $"/api/v1/me/favorites/{pageId}", new { }, etag);

    private static async Task<HttpResponseMessage> DeleteFavoriteAsync(HttpClient client, Guid pageId, string etag)
    {
        var csrf = await SetupHelper.GetCsrfTokenAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/me/favorites/{pageId}");
        request.Headers.Add(csrf.HeaderName, csrf.Value);
        request.Headers.Add("If-Match", $"\"{etag}\"");
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> VisitAsync(HttpClient client, Guid pageId) =>
        await SetupHelper.PostWithCsrfAsync(client, $"/api/v1/me/recent-pages/{pageId}", new { });

    private static async Task<RecentPagesResponse> GetRecentAsync(HttpClient client, int? limit = null)
    {
        using var response = await client.GetAsync(
            limit is null ? "/api/v1/me/recent-pages" : $"/api/v1/me/recent-pages?limit={limit}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<RecentPagesResponse>();
        Assert.NotNull(body);
        return body;
    }

    private static async Task<PageDetail> GetPageAsync(HttpClient client, Guid pageId)
    {
        var page = await client.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{pageId}");
        Assert.NotNull(page);
        return page;
    }

    [Fact]
    public async Task A_user_without_favourites_gets_an_empty_list_with_version_zero()
    {
        using var owner = await OwnerAsync();

        var favorites = await GetFavoritesAsync(owner);

        Assert.Equal("0", favorites.ETag);
        Assert.Empty(favorites.Items);
    }

    [Fact]
    public async Task A_reader_can_manage_own_favourites_without_creating_a_revision_or_changing_tags()
    {
        using var owner = await OwnerAsync();
        var page = await CreatePageAsync(owner, "Favoriet zonder revisie");
        using var reader = await ReaderAsync(owner, "favoriet-lezer@itworx.test");

        using var added = await PutFavoriteAsync(reader, page.Id, "0");
        var addedBody = await added.Content.ReadFromJsonAsync<FavoritesResponse>();
        var afterAdd = await GetPageAsync(owner, page.Id);

        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        Assert.NotNull(addedBody);
        Assert.Equal("1", addedBody.ETag);
        var item = Assert.Single(addedBody.Items);
        Assert.Equal(page.Id, item.PageId);
        Assert.Equal("Favoriet zonder revisie", item.Title);
        Assert.Equal(page.CurrentRevisionNumber, afterAdd.CurrentRevisionNumber);
        Assert.Equal(page.ETag, afterAdd.ETag);
        Assert.Equal(["bestaand-label"], afterAdd.Tags);

        using var removed = await DeleteFavoriteAsync(reader, page.Id, "1");
        var removedBody = await removed.Content.ReadFromJsonAsync<FavoritesResponse>();

        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.NotNull(removedBody);
        Assert.Equal("2", removedBody.ETag);
        Assert.Empty(removedBody.Items);
        Assert.Equal(page.CurrentRevisionNumber, (await GetPageAsync(owner, page.Id)).CurrentRevisionNumber);
    }

    [Fact]
    public async Task Two_users_keep_independent_favourites_and_recent_visits()
    {
        using var owner = await OwnerAsync();
        var first = await CreatePageAsync(owner, "Eigen favoriet eigenaar");
        var second = await CreatePageAsync(owner, "Eigen favoriet lezer");
        using var reader = await ReaderAsync(owner, "onafhankelijke-lezer@itworx.test");

        Assert.Equal(HttpStatusCode.OK, (await PutFavoriteAsync(owner, first.Id, "0")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutFavoriteAsync(reader, second.Id, "0")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await VisitAsync(owner, first.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await VisitAsync(reader, second.Id)).StatusCode);

        Assert.Equal(first.Id, Assert.Single((await GetFavoritesAsync(owner)).Items).PageId);
        Assert.Equal(second.Id, Assert.Single((await GetFavoritesAsync(reader)).Items).PageId);
        Assert.Equal(first.Id, Assert.Single((await GetRecentAsync(owner)).Items).PageId);
        Assert.Equal(second.Id, Assert.Single((await GetRecentAsync(reader)).Items).PageId);
    }

    [Fact]
    public async Task Favourite_changes_require_csrf_and_a_current_if_match()
    {
        using var owner = await OwnerAsync();
        var page = await CreatePageAsync(owner, "Voorwaardelijke favoriet");

        using var withoutCsrf = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/me/favorites/{page.Id}");
        withoutCsrf.Headers.Add("If-Match", "\"0\"");
        using var csrfResponse = await owner.SendAsync(withoutCsrf);
        using var missingIfMatch = await PutFavoriteAsync(owner, page.Id, null);
        using var malformedIfMatch = await PutFavoriteAsync(owner, page.Id, "niet-een-versie");
        using var first = await PutFavoriteAsync(owner, page.Id, "0");
        using var stale = await DeleteFavoriteAsync(owner, page.Id, "0");

        Assert.Equal(HttpStatusCode.BadRequest, csrfResponse.StatusCode);
        Assert.Equal((HttpStatusCode)428, missingIfMatch.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, malformedIfMatch.StatusCode);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Single((await GetFavoritesAsync(owner)).Items);
    }

    [Fact]
    public async Task Concurrent_additions_lose_no_data_one_wins_and_the_other_can_retry()
    {
        using var owner = await OwnerAsync();
        var first = await CreatePageAsync(owner, "Gelijktijdig A");
        var second = await CreatePageAsync(owner, "Gelijktijdig B");
        using var otherTab = await OwnerAsync();

        var firstWrite = PutFavoriteAsync(owner, first.Id, "0");
        var secondWrite = PutFavoriteAsync(otherTab, second.Id, "0");
        using var firstResponse = await firstWrite;
        using var secondResponse = await secondWrite;

        var statuses = new[] { firstResponse.StatusCode, secondResponse.StatusCode };
        Assert.Equal(1, statuses.Count(status => status == HttpStatusCode.OK));
        Assert.Equal(1, statuses.Count(status => status == HttpStatusCode.PreconditionFailed));

        var loserPage = firstResponse.StatusCode == HttpStatusCode.OK ? second.Id : first.Id;
        var current = await GetFavoritesAsync(owner);
        using var retry = await PutFavoriteAsync(owner, loserPage, current.ETag);

        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        var final = await GetFavoritesAsync(owner);
        Assert.Equal("2", final.ETag);
        Assert.Equal(new[] { first.Id, second.Id }.Order(), final.Items.Select(item => item.PageId).Order());
    }

    [Fact]
    public async Task Adding_an_existing_favourite_and_removing_an_absent_one_are_idempotent()
    {
        using var owner = await OwnerAsync();
        var page = await CreatePageAsync(owner, "Idempotente favoriet");
        var other = await CreatePageAsync(owner, "Nooit favoriet");

        using var first = await PutFavoriteAsync(owner, page.Id, "0");
        using var again = await PutFavoriteAsync(owner, page.Id, "1");
        using var removeAbsent = await DeleteFavoriteAsync(owner, other.Id, "1");

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal("1", (await again.Content.ReadFromJsonAsync<FavoritesResponse>())!.ETag);
        Assert.Equal(HttpStatusCode.OK, removeAbsent.StatusCode);
        Assert.Equal("1", (await removeAbsent.Content.ReadFromJsonAsync<FavoritesResponse>())!.ETag);
        Assert.Single((await GetFavoritesAsync(owner)).Items);
    }

    [Fact]
    public async Task Trashed_pages_are_hidden_retained_and_restored_but_cannot_be_newly_added_or_visited()
    {
        using var owner = await OwnerAsync();
        var page = await CreatePageAsync(owner, "Favoriet naar prullenbak");
        var unfavorited = await CreatePageAsync(owner, "Rechtstreeks naar prullenbak");
        Assert.Equal(HttpStatusCode.OK, (await PutFavoriteAsync(owner, page.Id, "0")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await VisitAsync(owner, page.Id)).StatusCode);

        using var trash = await SetupHelper.PostWithCsrfAndIfMatchAsync(owner, $"/api/v1/pages/{page.Id}/trash", (object?)null, page.ETag);
        Assert.Equal(HttpStatusCode.OK, trash.StatusCode);
        using var trashOther = await SetupHelper.PostWithCsrfAndIfMatchAsync(
            owner, $"/api/v1/pages/{unfavorited.Id}/trash", (object?)null, unfavorited.ETag);
        Assert.Equal(HttpStatusCode.OK, trashOther.StatusCode);

        var whileTrashed = await GetFavoritesAsync(owner);
        Assert.Empty(whileTrashed.Items);
        Assert.Empty((await GetRecentAsync(owner)).Items);
        Assert.Equal(HttpStatusCode.NotFound, (await PutFavoriteAsync(owner, unfavorited.Id, whileTrashed.ETag)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await VisitAsync(owner, unfavorited.Id)).StatusCode);

        var trashed = await GetPageAsync(owner, page.Id);
        using var restore = await SetupHelper.PostWithCsrfAndIfMatchAsync(owner, $"/api/v1/pages/{page.Id}/restore", (object?)null, trashed.ETag);
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);

        Assert.Equal(page.Id, Assert.Single((await GetFavoritesAsync(owner)).Items).PageId);
        Assert.Equal(page.Id, Assert.Single((await GetRecentAsync(owner)).Items).PageId);
    }

    [Fact]
    public async Task A_page_in_another_workspace_or_an_unknown_page_is_not_found()
    {
        using var owner = await OwnerAsync();
        Guid foreignPageId;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
            var ownerId = await db.Users.Where(user => user.Email == OwnerEmail).Select(user => user.Id).SingleAsync();
            var now = DateTimeOffset.UtcNow;
            var foreignWorkspace = Workspace.Create(WorkspaceName.Create("Vreemde workspace"), now);
            db.Workspaces.Add(foreignWorkspace);
            var foreignPage = Page.Create(
                foreignWorkspace.Id, null, SortKey.First(), PageTitle.Create("Vreemde pagina"),
                DocumentType.WikiPage, "Geheim.", ownerId, now);
            db.Pages.Add(foreignPage);
            await db.SaveChangesAsync();
            foreignPageId = foreignPage.Id;
        }

        Assert.Equal(HttpStatusCode.NotFound, (await PutFavoriteAsync(owner, foreignPageId, "0")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await VisitAsync(owner, foreignPageId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PutFavoriteAsync(owner, Guid.NewGuid(), "0")).StatusCode);
        Assert.Empty((await GetFavoritesAsync(owner)).Items);
        Assert.Empty((await GetRecentAsync(owner)).Items);
    }

    [Fact]
    public async Task A_user_whose_membership_was_revoked_is_denied()
    {
        using var owner = await OwnerAsync();
        var page = await CreatePageAsync(owner, "Ingetrokken lidmaatschap");
        const string email = "ingetrokken-lezer@itworx.test";
        using var reader = await ReaderAsync(owner, email);
        Assert.Equal(HttpStatusCode.OK, (await PutFavoriteAsync(reader, page.Id, "0")).StatusCode);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
            var readerId = await db.Users.Where(user => user.Email == email).Select(user => user.Id).SingleAsync();
            var removed = await db.WorkspaceMemberships.Where(membership => membership.UserId == readerId).ExecuteDeleteAsync();
            Assert.Equal(1, removed);
        }

        using var favorites = await reader.GetAsync("/api/v1/me/favorites");
        using var recent = await reader.GetAsync("/api/v1/me/recent-pages");
        using var visit = await VisitAsync(reader, page.Id);

        Assert.Equal(HttpStatusCode.Forbidden, favorites.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, recent.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, visit.StatusCode);
    }

    [Fact]
    public async Task A_service_account_token_cannot_use_personal_navigation()
    {
        using var owner = await OwnerAsync();
        var page = await CreatePageAsync(owner, "Geen serviceaccount");
        using var accountResponse = await SetupHelper.PostWithCsrfAsync(
            owner, "/api/v1/service-accounts",
            new CreateServiceAccountRequest("Persoonlijke navigatie test", "Test", ["pages:read", "knowledge:search"]));
        Assert.Equal(HttpStatusCode.OK, accountResponse.StatusCode);
        var token = await accountResponse.Content.ReadFromJsonAsync<CreatedServiceAccountToken>();
        Assert.NotNull(token);

        using var service = Factory.CreateClient();
        service.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.RawToken);

        using var favorites = await service.GetAsync("/api/v1/me/favorites");
        using var recent = await service.GetAsync("/api/v1/me/recent-pages");
        using var put = await service.PutAsync($"/api/v1/me/favorites/{page.Id}", JsonContent.Create(new { }));

        Assert.Equal(HttpStatusCode.Unauthorized, favorites.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, recent.StatusCode);
        Assert.False(put.IsSuccessStatusCode);
        Assert.Empty((await GetFavoritesAsync(owner)).Items);
    }

    [Fact]
    public async Task Recent_visits_are_deduplicated_newest_first_and_limited()
    {
        using var owner = await OwnerAsync();
        var a = await CreatePageAsync(owner, "Recent A");
        var b = await CreatePageAsync(owner, "Recent B");
        var c = await CreatePageAsync(owner, "Recent C");

        foreach (var page in new[] { a, b, c, a })
        {
            Assert.Equal(HttpStatusCode.NoContent, (await VisitAsync(owner, page.Id)).StatusCode);
        }

        Assert.Equal([a.Id, c.Id, b.Id], (await GetRecentAsync(owner)).Items.Select(item => item.PageId));
        Assert.Equal([a.Id, c.Id], (await GetRecentAsync(owner, 2)).Items.Select(item => item.PageId));
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync("/api/v1/me/recent-pages?limit=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync("/api/v1/me/recent-pages?limit=51")).StatusCode);
        Assert.Equal(c.CurrentRevisionNumber, (await GetPageAsync(owner, c.Id)).CurrentRevisionNumber);
    }

    [Fact]
    public async Task Recent_history_is_trimmed_to_the_newest_fifty_visits()
    {
        using var owner = await OwnerAsync();
        var pages = new List<PageDetail>();
        for (var index = 0; index < 52; index++)
        {
            var page = await CreatePageAsync(owner, $"Bezoek {index:D2}");
            pages.Add(page);
            Assert.Equal(HttpStatusCode.NoContent, (await VisitAsync(owner, page.Id)).StatusCode);
        }

        var recent = await GetRecentAsync(owner, 50);

        Assert.Equal(pages.Skip(2).Reverse().Select(page => page.Id), recent.Items.Select(item => item.PageId));
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
        Assert.Equal(50, await db.RecentPageVisits.CountAsync());
    }
}

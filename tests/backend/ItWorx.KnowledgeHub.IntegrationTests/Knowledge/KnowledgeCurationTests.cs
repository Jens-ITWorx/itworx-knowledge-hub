using System.Net;
using System.Net.Http.Json;
using ItWorx.KnowledgeHub.Contracts.Activity;
using ItWorx.KnowledgeHub.Contracts.Admin;
using ItWorx.KnowledgeHub.Contracts.Knowledge;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ItWorx.KnowledgeHub.IntegrationTests.Knowledge;

/// <summary>
/// M12: workspace-wide label management with reversible operations, and the content
/// review overview. Real PostgreSQL, real authorization and CSRF.
/// </summary>
[Collection(PostgresTestGroup.Name)]
public sealed class KnowledgeCurationTests(PostgresContainerFixture postgres) : OwnerSetupTestBase(postgres)
{
    private async Task<HttpClient> OwnerAsync()
    {
        var client = Factory.CreateClient();
        Assert.True((await SetupHelper.LoginAsync(client, OwnerEmail, OwnerPassword)).IsSuccessStatusCode);
        return client;
    }

    private async Task<HttpClient> MemberAsync(HttpClient owner, string email, string role)
    {
        var password = $"Fixture1!{Guid.NewGuid():N}";
        var created = await SetupHelper.PostWithCsrfAsync(owner, "/api/v1/admin/users", new CreateUserRequest("Lid " + role, email, password, role));
        Assert.True(created.IsSuccessStatusCode);
        var client = Factory.CreateClient();
        Assert.True((await SetupHelper.LoginAsync(client, email, password)).IsSuccessStatusCode);
        return client;
    }

    private static async Task<PageDetail> CreatePageAsync(HttpClient client, string title, params string[] tags)
    {
        using var response = await SetupHelper.PostWithCsrfAsync(
            client, "/api/v1/pages", new CreatePageRequest(null, title, "WikiPage", "Inhoud van " + title + ".", null, tags));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PageDetail>())!;
    }

    private static async Task<PageDetail> GetAsync(HttpClient client, Guid pageId) =>
        (await client.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{pageId}"))!;

    private static async Task<HttpResponseMessage> OperateAsync(HttpClient client, string kind, string[] sources, string? target, bool preview = false) =>
        await SetupHelper.PostWithCsrfAsync(client, preview ? "/api/v1/tags/operations/preview" : "/api/v1/tags/operations",
            new TagOperationRequest(kind, sources, target));

    private static async Task<TagListResponse> TagsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<TagListResponse>("/api/v1/tags"))!;

    [Fact]
    public async Task The_label_list_groups_casing_and_counts_active_and_trashed_pages()
    {
        using var owner = await OwnerAsync();
        await CreatePageAsync(owner, "Een", "Docker", "Linux");
        await CreatePageAsync(owner, "Twee", "Docker");
        var trashed = await CreatePageAsync(owner, "Drie", "docker");
        var current = await GetAsync(owner, trashed.Id);
        Assert.Equal(HttpStatusCode.OK, (await SetupHelper.PostWithCsrfAndIfMatchAsync(owner, $"/api/v1/pages/{trashed.Id}/trash", (object?)null, current.ETag)).StatusCode);

        var tags = await TagsAsync(owner);

        var docker = Assert.Single(tags.Items, item => item.Tag.Equals("docker", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Docker", docker.Tag);
        Assert.Equal(2, docker.ActivePageCount);
        Assert.Equal(1, docker.TrashedPageCount);
        Assert.Contains(tags.Items, item => item.Tag == "Linux" && item.ActivePageCount == 1);
    }

    [Fact]
    public async Task Renaming_and_merging_change_every_page_without_new_revisions_and_are_audited()
    {
        using var owner = await OwnerAsync();
        var first = await CreatePageAsync(owner, "Eerste", "school", "Linux");
        var second = await CreatePageAsync(owner, "Tweede", "School", "opleiding");
        var unrelated = await CreatePageAsync(owner, "Derde", "Linux");

        var preview = await OperateAsync(owner, "rename", ["school", "opleiding"], "Opleiding", preview: true);
        var previewBody = (await preview.Content.ReadFromJsonAsync<TagOperationPreviewResponse>())!;
        Assert.Equal(2, previewBody.AffectedPageCount);
        Assert.Equal(["school", "Linux"], (await GetAsync(owner, first.Id)).Tags);

        var applied = await OperateAsync(owner, "rename", ["school", "opleiding"], "Opleiding");
        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
        Assert.Equal(2, (await applied.Content.ReadFromJsonAsync<TagOperationResponse>())!.AffectedPageCount);

        var firstAfter = await GetAsync(owner, first.Id);
        Assert.Equal(["Opleiding", "Linux"], firstAfter.Tags);
        Assert.Equal(["Opleiding"], (await GetAsync(owner, second.Id)).Tags);
        Assert.Equal(["Linux"], (await GetAsync(owner, unrelated.Id)).Tags);
        Assert.Equal(first.CurrentRevisionNumber, firstAfter.CurrentRevisionNumber);
        Assert.NotEqual(first.ETag, firstAfter.ETag);

        var audit = (await owner.GetFromJsonAsync<AdminAuditListResponse>("/api/v1/admin/audit-log?limit=50"))!.Items;
        Assert.Contains(audit, item => item.Action == "tags.renamed" && item.Summary.Contains("'Opleiding'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Removing_a_label_and_undoing_restores_only_pages_not_changed_since()
    {
        using var owner = await OwnerAsync();
        var kept = await CreatePageAsync(owner, "Blijft", "oud", "Linux");
        var editedLater = await CreatePageAsync(owner, "Later bewerkt", "oud");

        var removed = await OperateAsync(owner, "remove", ["OUD"], null);
        var operationId = (await removed.Content.ReadFromJsonAsync<TagOperationResponse>())!.Id;
        Assert.Equal(["Linux"], (await GetAsync(owner, kept.Id)).Tags);

        var later = await GetAsync(owner, editedLater.Id);
        var update = await SetupHelper.PutWithCsrfAsync(owner, $"/api/v1/pages/{later.Id}",
            new UpdatePageRequest(later.Title, later.Markdown, later.DocumentType, later.DocumentStatus, null, ["nieuw"]), later.ETag);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var undo = await SetupHelper.PostWithCsrfAsync<object?>(owner, $"/api/v1/tags/operations/{operationId}/undo", null);
        Assert.Equal(HttpStatusCode.OK, undo.StatusCode);
        var undoBody = (await undo.Content.ReadFromJsonAsync<UndoTagOperationResponse>())!;
        Assert.Equal(1, undoBody.RestoredPageCount);
        Assert.Equal(1, undoBody.SkippedPageCount);
        Assert.Equal(["oud", "Linux"], (await GetAsync(owner, kept.Id)).Tags);
        Assert.Equal(["nieuw"], (await GetAsync(owner, editedLater.Id)).Tags);

        var again = await SetupHelper.PostWithCsrfAsync<object?>(owner, $"/api/v1/tags/operations/{operationId}/undo", null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        var history = (await owner.GetFromJsonAsync<TagOperationListResponse>("/api/v1/tags/operations"))!;
        var entry = Assert.Single(history.Items);
        Assert.Equal("remove", entry.Kind);
        Assert.NotNull(entry.UndoneAt);
        Assert.Equal("Eigenaar Testpersoon", entry.CreatedByName);
    }

    [Fact]
    public async Task Invalid_or_empty_operations_change_nothing()
    {
        using var owner = await OwnerAsync();
        await CreatePageAsync(owner, "Pagina", "Linux");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await OperateAsync(owner, "explode", ["Linux"], null)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await OperateAsync(owner, "rename", ["Linux"], "Linux")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await OperateAsync(owner, "rename", ["Linux"], " ")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await OperateAsync(owner, "remove", ["bestaat-niet"], null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SetupHelper.PostWithCsrfAsync<object?>(owner, $"/api/v1/tags/operations/{Guid.NewGuid()}/undo", null)).StatusCode);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
        Assert.Equal(0, await db.TagOperations.CountAsync());
    }

    [Fact]
    public async Task Readers_can_see_labels_and_the_review_overview_but_cannot_change_labels()
    {
        using var owner = await OwnerAsync();
        await CreatePageAsync(owner, "Pagina", "Linux");
        using var reader = await MemberAsync(owner, "lezer@itworx.test", "Reader");
        using var anonymous = Factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/v1/tags")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/v1/pages/review-summary")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/v1/pages/review-queue?state=never")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await OperateAsync(reader, "remove", ["Linux"], null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await OperateAsync(reader, "remove", ["Linux"], null, preview: true)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/v1/tags/operations")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/tags")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/pages/review-queue?state=never")).StatusCode);

        // Without the CSRF header an editor's mutation is refused as well.
        var noCsrf = await owner.PostAsJsonAsync("/api/v1/tags/operations", new TagOperationRequest("remove", ["Linux"], null));
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        Assert.Equal(["Linux"], (await TagsAsync(owner)).Items.Select(item => item.Tag));
    }

    [Fact]
    public async Task The_review_overview_separates_never_outdated_and_due_pages_and_pages_through_them()
    {
        using var owner = await OwnerAsync();
        var never = new List<PageDetail>();
        for (var index = 0; index < 3; index++)
        {
            never.Add(await CreatePageAsync(owner, $"Nooit {index}"));
        }

        var outdated = await CreatePageAsync(owner, "Verouderd");
        Assert.Equal(HttpStatusCode.OK, (await SetupHelper.PostWithCsrfAndIfMatchAsync(owner, $"/api/v1/pages/{outdated.Id}/review", new { }, outdated.ETag)).StatusCode);
        var reviewed = await GetAsync(owner, outdated.Id);
        Assert.Equal(HttpStatusCode.OK, (await SetupHelper.PutWithCsrfAsync(owner, $"/api/v1/pages/{outdated.Id}",
            new UpdatePageRequest(reviewed.Title, reviewed.Markdown + " Aangepast.", reviewed.DocumentType, reviewed.DocumentStatus, null), reviewed.ETag)).StatusCode);

        var due = await CreatePageAsync(owner, "Lang geleden nagekeken");
        Assert.Equal(HttpStatusCode.OK, (await SetupHelper.PostWithCsrfAndIfMatchAsync(owner, $"/api/v1/pages/{due.Id}/review", new { }, due.ETag)).StatusCode);
        var current = await CreatePageAsync(owner, "Net nagekeken");
        Assert.Equal(HttpStatusCode.OK, (await SetupHelper.PostWithCsrfAndIfMatchAsync(owner, $"/api/v1/pages/{current.Id}/review", new { }, current.ETag)).StatusCode);
        await BackdateReviewAsync(due.Id, TimeSpan.FromDays(200));

        var trashedNever = await CreatePageAsync(owner, "In prullenbak");
        Assert.Equal(HttpStatusCode.OK, (await SetupHelper.PostWithCsrfAndIfMatchAsync(owner, $"/api/v1/pages/{trashedNever.Id}/trash", (object?)null, trashedNever.ETag)).StatusCode);

        var summary = (await owner.GetFromJsonAsync<ReviewSummaryResponse>("/api/v1/pages/review-summary"))!;
        Assert.Equal((3, 1, 1, 1, 180), (summary.Never, summary.Outdated, summary.Due, summary.Current, summary.DueAfterDays));

        // Never: newest change first, two per page, cursor continues without overlap.
        var firstPage = (await owner.GetFromJsonAsync<ReviewQueueResponse>("/api/v1/pages/review-queue?state=never&limit=2"))!;
        Assert.Equal(2, firstPage.Items.Count);
        Assert.NotNull(firstPage.NextCursor);
        var secondPage = (await owner.GetFromJsonAsync<ReviewQueueResponse>($"/api/v1/pages/review-queue?state=never&limit=2&cursor={firstPage.NextCursor}"))!;
        Assert.Null(secondPage.NextCursor);
        var allNever = firstPage.Items.Concat(secondPage.Items).Select(item => item.PageId).ToList();
        Assert.Equal(never.Select(page => page.Id).Reverse(), allNever);

        var outdatedItem = Assert.Single((await owner.GetFromJsonAsync<ReviewQueueResponse>("/api/v1/pages/review-queue?state=outdated"))!.Items);
        Assert.Equal(outdated.Id, outdatedItem.PageId);
        Assert.True(outdatedItem.CurrentRevisionNumber > outdatedItem.ReviewedRevisionNumber);

        var dueItem = Assert.Single((await owner.GetFromJsonAsync<ReviewQueueResponse>("/api/v1/pages/review-queue?state=due"))!.Items);
        Assert.Equal(due.Id, dueItem.PageId);
        // A one-day threshold still leaves the page reviewed today out of the due list.
        Assert.Single((await owner.GetFromJsonAsync<ReviewQueueResponse>("/api/v1/pages/review-queue?state=due&dueAfterDays=1"))!.Items);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await owner.GetAsync("/api/v1/pages/review-queue?state=all")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await owner.GetAsync("/api/v1/pages/review-queue?state=never&cursor=not-a-cursor")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await owner.GetAsync("/api/v1/pages/review-summary?dueAfterDays=0")).StatusCode);
    }

    private async Task BackdateReviewAsync(Guid pageId, TimeSpan age)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
        var reviewedAt = DateTimeOffset.UtcNow - age;
        await db.Database.ExecuteSqlAsync($"UPDATE pages SET reviewed_at = {reviewedAt} WHERE id = {pageId}");
    }
}

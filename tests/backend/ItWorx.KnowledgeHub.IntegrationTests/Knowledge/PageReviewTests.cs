using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ItWorx.KnowledgeHub.Contracts.Admin;
using ItWorx.KnowledgeHub.Contracts.Automation;
using ItWorx.KnowledgeHub.Contracts.Knowledge;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;
using ItWorx.KnowledgeHub.IntegrationTests.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace ItWorx.KnowledgeHub.IntegrationTests.Knowledge;

/// <summary>
/// M10-A04: review metadata identifies the reviewed content revision, is set only by
/// a human Editor/Administrator against the version they read, creates no revision,
/// is audited, and turns visibly out of date after a later edit.
/// </summary>
[Collection(PostgresTestGroup.Name)]
public sealed class PageReviewTests(PostgresContainerFixture postgres) : OwnerSetupTestBase(postgres)
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private async Task<HttpClient> LoginAsync(string email, string password)
    {
        var client = Factory.CreateClient();
        using var response = await SetupHelper.LoginAsync(client, email, password);
        Assert.True(response.IsSuccessStatusCode);
        return client;
    }

    private Task<HttpClient> OwnerAsync() => LoginAsync(OwnerEmail, OwnerPassword);

    private static async Task<PageDetail> CreatePageAsync(HttpClient client, string title)
    {
        using var response = await SetupHelper.PostWithCsrfAsync(
            client, "/api/v1/pages", new CreatePageRequest(null, title, "WikiPage", "Eerste versie.", null));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PageDetail>())!;
    }

    private static Task<HttpResponseMessage> ReviewAsync(HttpClient client, Guid pageId, string? etag) =>
        etag is null
            ? SetupHelper.PostWithCsrfAsync(client, $"/api/v1/pages/{pageId}/review", new { })
            : SetupHelper.PostWithCsrfAndIfMatchAsync(client, $"/api/v1/pages/{pageId}/review", new { }, etag);

    private static async Task<PageDetail> GetAsync(HttpClient client, Guid pageId) =>
        (await client.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{pageId}"))!;

    [Fact]
    public async Task Reviewing_records_the_current_revision_without_creating_one_and_is_audited()
    {
        using var owner = await OwnerAsync();
        var created = await CreatePageAsync(owner, "Te controleren");
        // Re-read so timestamps carry the stored (microsecond) precision.
        var page = await GetAsync(owner, created.Id);
        Assert.Null(page.Review);

        using var response = await ReviewAsync(owner, page.Id, page.ETag);
        var reviewed = await response.Content.ReadFromJsonAsync<PageDetail>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(reviewed?.Review);
        Assert.Equal(page.CurrentRevisionNumber, reviewed.Review.ReviewedRevisionNumber);
        Assert.True(reviewed.Review.IsCurrent);
        Assert.Equal("Eigenaar Testpersoon", reviewed.Review.ReviewedByName);
        Assert.Equal(page.CurrentRevisionNumber, reviewed.CurrentRevisionNumber);
        Assert.Equal(page.UpdatedAt, reviewed.UpdatedAt);
        Assert.Equal($"\"{reviewed.ETag}\"", response.Headers.ETag?.Tag);
        Assert.NotEqual(page.ETag, reviewed.ETag);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
        Assert.Equal(1, await db.PageRevisions.CountAsync(revision => revision.PageId == page.Id));
        var audit = await db.AuditEvents.SingleAsync(item => item.Action == "page.reviewed" && item.TargetId == page.Id.ToString());
        Assert.Equal(reviewed.Review.ReviewedBy, audit.ActorId);
        Assert.Contains($"revisie {page.CurrentRevisionNumber}", audit.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_later_edit_makes_the_review_visibly_out_of_date()
    {
        using var owner = await OwnerAsync();
        var page = await CreatePageAsync(owner, "Wordt later gewijzigd");
        using var reviewResponse = await ReviewAsync(owner, page.Id, page.ETag);
        var reviewed = (await reviewResponse.Content.ReadFromJsonAsync<PageDetail>())!;

        using var update = await SetupHelper.PutWithCsrfAsync(owner, $"/api/v1/pages/{page.Id}",
            new UpdatePageRequest(reviewed.Title, "Tweede versie.", "WikiPage", "Active", "Inhoud aangepast."), reviewed.ETag);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var after = await GetAsync(owner, page.Id);

        Assert.Equal(page.CurrentRevisionNumber + 1, after.CurrentRevisionNumber);
        Assert.NotNull(after.Review);
        Assert.False(after.Review.IsCurrent);
        Assert.Equal(page.CurrentRevisionNumber, after.Review.ReviewedRevisionNumber);

        using var again = await ReviewAsync(owner, page.Id, after.ETag);
        var reReviewed = (await again.Content.ReadFromJsonAsync<PageDetail>())!;
        Assert.True(reReviewed.Review!.IsCurrent);
        Assert.Equal(after.CurrentRevisionNumber, reReviewed.Review.ReviewedRevisionNumber);
    }

    [Fact]
    public async Task A_review_of_a_version_that_was_edited_in_the_meantime_is_rejected()
    {
        using var owner = await OwnerAsync();
        var page = await CreatePageAsync(owner, "Parallel bewerkt");

        using var edit = await SetupHelper.PutWithCsrfAsync(owner, $"/api/v1/pages/{page.Id}",
            new UpdatePageRequest(page.Title, "Andere tekst.", "WikiPage", "Active", "Parallel."), page.ETag);
        using var staleReview = await ReviewAsync(owner, page.Id, page.ETag);

        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, staleReview.StatusCode);
        Assert.Null((await GetAsync(owner, page.Id)).Review);
    }

    [Fact]
    public async Task Readers_service_accounts_and_requests_without_preconditions_cannot_review()
    {
        using var owner = await OwnerAsync();
        var page = await CreatePageAsync(owner, "Beveiligde controle");
        using var created = await SetupHelper.PostWithCsrfAsync(owner, "/api/v1/admin/users",
            new CreateUserRequest("Lezer", "controle-lezer@itworx.test", "reader-strong-password", "Reader"));
        using var reader = await LoginAsync("controle-lezer@itworx.test", "reader-strong-password");
        using var account = await SetupHelper.PostWithCsrfAsync(owner, "/api/v1/service-accounts",
            new CreateServiceAccountRequest("Reviewpoging", "Test", ["pages:read", "pages:write"]));
        var token = (await account.Content.ReadFromJsonAsync<CreatedServiceAccountToken>())!;
        using var service = Factory.CreateClient();
        service.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.RawToken);
        using var serviceRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/pages/{page.Id}/review");
        serviceRequest.Headers.Add("If-Match", $"\"{page.ETag}\"");

        using var readerResponse = await ReviewAsync(reader, page.Id, page.ETag);
        using var serviceResponse = await service.SendAsync(serviceRequest);
        using var missingIfMatch = await ReviewAsync(owner, page.Id, null);
        using var withoutCsrf = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/pages/{page.Id}/review");
        withoutCsrf.Headers.Add("If-Match", $"\"{page.ETag}\"");
        using var csrfResponse = await owner.SendAsync(withoutCsrf);

        Assert.Equal(HttpStatusCode.Forbidden, readerResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, serviceResponse.StatusCode);
        Assert.Equal((HttpStatusCode)428, missingIfMatch.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, csrfResponse.StatusCode);
        Assert.Null((await GetAsync(owner, page.Id)).Review);
    }

    [Fact]
    public async Task A_service_account_reads_review_metadata_without_the_reviewer_email()
    {
        using var owner = await OwnerAsync();
        var page = await CreatePageAsync(owner, "Gelezen door automatisering");
        using var review = await ReviewAsync(owner, page.Id, page.ETag);
        Assert.Equal(HttpStatusCode.OK, review.StatusCode);
        using var account = await SetupHelper.PostWithCsrfAsync(owner, "/api/v1/service-accounts",
            new CreateServiceAccountRequest("Lezende automatisering", "Test", ["pages:read"]));
        var token = (await account.Content.ReadFromJsonAsync<CreatedServiceAccountToken>())!;
        using var service = Factory.CreateClient();
        service.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.RawToken);

        using var response = await service.GetAsync($"/api/v1/pages/{page.Id}");
        var body = await response.Content.ReadAsStringAsync();
        var detail = JsonSerializer.Deserialize<PageDetail>(body, WebJson)!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Eigenaar Testpersoon", detail.Review?.ReviewedByName);
        Assert.True(detail.Review!.IsCurrent);
        Assert.DoesNotContain(OwnerEmail, body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_trashed_page_cannot_be_reviewed()
    {
        using var owner = await OwnerAsync();
        var page = await CreatePageAsync(owner, "In prullenbak");
        using var trash = await SetupHelper.PostWithCsrfAndIfMatchAsync(owner, $"/api/v1/pages/{page.Id}/trash", (object?)null, page.ETag);
        var trashed = await GetAsync(owner, page.Id);

        using var response = await ReviewAsync(owner, page.Id, trashed.ETag);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Null((await GetAsync(owner, page.Id)).Review);
    }
}

[Collection(PostgresTestGroup.Name)]
public sealed class PageReviewMigrationTests(PostgresContainerFixture postgres)
{
    [Fact]
    public async Task Existing_pages_migrate_as_never_reviewed_with_content_unchanged()
    {
        await using var target = await RestoreTargetDatabase.CreateAsync(postgres);
        var options = new DbContextOptionsBuilder<KnowledgeHubDbContext>()
            .UseNpgsql(target.ConnectionString)
            .UseSnakeCaseNamingConvention().Options;
        await using var db = new KnowledgeHubDbContext(options);
        var migrator = db.GetService<IMigrator>();
        const string previous = "20261022022403_AddKnowledgeTreeWidthPreference";
        await migrator.MigrateAsync(previous);

        var now = DateTimeOffset.UtcNow;
        var workspace = Workspace.Create(WorkspaceName.Create("Bestaand"), now);
        db.Workspaces.Add(workspace);
        await db.SaveChangesAsync();
        var pageId = Guid.NewGuid();
        // The previous schema has no review columns; insert the page as that release would.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO pages (id, workspace_id, parent_page_id, sort_key, title, slug, markdown, document_type,
                document_status, current_revision_number, content_hash, created_at, updated_at, tags)
            VALUES ({pageId}, {workspace.Id}, NULL, '000000001000', 'Bestaande pagina', 'bestaande-pagina',
                'Bestaande inhoud.', 0, 1, 3, 'hash', {now}, {now}, ARRAY[]::text[])
            """);

        await migrator.MigrateAsync();
        db.ChangeTracker.Clear();

        var page = await db.Pages.AsNoTracking().SingleAsync();
        Assert.Null(page.ReviewedBy);
        Assert.Null(page.ReviewedAt);
        Assert.Null(page.ReviewedRevisionNumber);
        Assert.False(page.IsReviewCurrent);
        Assert.Equal("Bestaande inhoud.", page.Markdown);
        Assert.Equal(3, page.CurrentRevisionNumber);

        await migrator.MigrateAsync(previous);
        await migrator.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }
}

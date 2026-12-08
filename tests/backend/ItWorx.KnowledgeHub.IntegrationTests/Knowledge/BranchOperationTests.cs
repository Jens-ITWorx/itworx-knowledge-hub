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
/// ADR-047: status and label changes on a page and its non-trashed descendants, with
/// preview, one transaction, revisions and outbox events for status, audit, and undo that
/// never overwrites later work. Real PostgreSQL, real authorization and CSRF.
/// </summary>
[Collection(PostgresTestGroup.Name)]
public sealed class BranchOperationTests(PostgresContainerFixture postgres) : OwnerSetupTestBase(postgres)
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

    private static async Task<PageDetail> CreatePageAsync(HttpClient client, string title, Guid? parent = null, params string[] tags)
    {
        using var response = await SetupHelper.PostWithCsrfAsync(
            client, "/api/v1/pages", new CreatePageRequest(parent, title, "WikiPage", "Inhoud van " + title + ".", null, tags));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PageDetail>())!;
    }

    private static async Task<PageDetail> GetAsync(HttpClient client, Guid pageId) =>
        (await client.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{pageId}"))!;

    private static Task<HttpResponseMessage> OperateAsync(HttpClient client, Guid root, string kind, string? status = null, string[]? labels = null, bool preview = false) =>
        SetupHelper.PostWithCsrfAsync(client, preview ? "/api/v1/branch-operations/preview" : "/api/v1/branch-operations",
            new BranchOperationRequest(root, kind, status, labels));

    /// <summary>Unraid (root) / Netwerk / VLAN, Unraid / Back-up, and a trashed child with
    /// its own child below Unraid. Plus an unrelated page outside the branch.</summary>
    private static async Task<(PageDetail Root, PageDetail Network, PageDetail Vlan, PageDetail Backup, PageDetail Trashed, PageDetail UnderTrashed, PageDetail Outside)> TreeAsync(HttpClient owner)
    {
        var root = await CreatePageAsync(owner, "Unraid");
        var network = await CreatePageAsync(owner, "Netwerk", root.Id);
        var vlan = await CreatePageAsync(owner, "VLAN", network.Id, "netwerk");
        var backup = await CreatePageAsync(owner, "Back-up", root.Id);
        var trashed = await CreatePageAsync(owner, "Oud", root.Id);
        var underTrashed = await CreatePageAsync(owner, "Onder oud", trashed.Id);
        var outside = await CreatePageAsync(owner, "Elders");
        var current = await GetAsync(owner, trashed.Id);
        Assert.Equal(HttpStatusCode.OK, (await SetupHelper.PostWithCsrfAndIfMatchAsync(owner, $"/api/v1/pages/{trashed.Id}/trash", (object?)null, current.ETag)).StatusCode);
        return (root, network, vlan, backup, trashed, underTrashed, outside);
    }

    [Fact]
    public async Task Setting_a_status_on_a_branch_publishes_one_revision_per_page_with_outbox_events_and_audit()
    {
        using var owner = await OwnerAsync();
        var tree = await TreeAsync(owner);

        var previewResponse = await OperateAsync(owner, tree.Root.Id, "set-status", "Active", preview: true);
        Assert.Equal(HttpStatusCode.OK, previewResponse.StatusCode);
        var preview = (await previewResponse.Content.ReadFromJsonAsync<BranchOperationPreviewResponse>())!;
        Assert.Equal((4, 4, 0), (preview.BranchPageCount, preview.AffectedPageCount, preview.SkippedPageCount));
        Assert.Equal("Unraid", preview.SamplePageTitles[0]);
        Assert.Equal("Draft", (await GetAsync(owner, tree.Vlan.Id)).DocumentStatus);

        var applied = await OperateAsync(owner, tree.Root.Id, "set-status", "Active");
        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
        Assert.Equal(4, (await applied.Content.ReadFromJsonAsync<BranchOperationResponse>())!.AffectedPageCount);

        foreach (var page in new[] { tree.Root, tree.Network, tree.Vlan, tree.Backup })
        {
            var detail = await GetAsync(owner, page.Id);
            Assert.Equal(("Active", 2L), (detail.DocumentStatus, detail.CurrentRevisionNumber));
            Assert.Equal(page.Markdown, detail.Markdown);
            var revisions = (await owner.GetFromJsonAsync<IReadOnlyList<PageRevisionSummary>>($"/api/v1/pages/{page.Id}/revisions"))!;
            var latest = revisions.MaxBy(revision => revision.RevisionNumber)!;
            Assert.Equal("Active", latest.DocumentStatus);
            Assert.Contains("takbewerking op 'Unraid'", latest.ChangeSummary, StringComparison.Ordinal);
        }

        // Pages outside the branch and the trashed sub-branch are untouched.
        Assert.Equal("Draft", (await GetAsync(owner, tree.Outside.Id)).DocumentStatus);
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
        var underTrashed = await db.Pages.AsNoTracking().SingleAsync(page => page.Id == tree.UnderTrashed.Id);
        Assert.Equal((Domain.Knowledge.DocumentStatus.Draft, 1L), (underTrashed.DocumentStatus, underTrashed.CurrentRevisionNumber));
        var events = await db.OutboxMessages.AsNoTracking()
            .Where(message => message.EventType == "page.updated.v1" && message.AggregateId == tree.Vlan.Id.ToString())
            .CountAsync();
        Assert.Equal(1, events);

        var audit = (await owner.GetFromJsonAsync<AdminAuditListResponse>("/api/v1/admin/audit-log?limit=50"))!.Items;
        Assert.Contains(audit, item => item.Action == "branch.status_set" && item.Summary.Contains("4 pagina's in tak 'Unraid'", StringComparison.Ordinal));
        var history = (await owner.GetFromJsonAsync<BranchOperationListResponse>("/api/v1/branch-operations"))!.Items;
        var entry = Assert.Single(history);
        Assert.Equal(("set-status", "Active", 4, "Unraid"), (entry.Kind, entry.Status, entry.AffectedPageCount, entry.RootTitle));
    }

    [Fact]
    public async Task Labels_are_added_and_removed_across_a_branch_without_new_revisions()
    {
        using var owner = await OwnerAsync();
        var tree = await TreeAsync(owner);

        var added = await OperateAsync(owner, tree.Network.Id, "add-labels", labels: ["rag:publish", "rag:space:unraid"]);
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        Assert.Equal(2, (await added.Content.ReadFromJsonAsync<BranchOperationResponse>())!.AffectedPageCount);

        var vlan = await GetAsync(owner, tree.Vlan.Id);
        Assert.Equal(["netwerk", "rag:publish", "rag:space:unraid"], vlan.Tags);
        Assert.Equal(1, vlan.CurrentRevisionNumber);
        Assert.Empty((await GetAsync(owner, tree.Backup.Id)).Tags);

        var removed = await OperateAsync(owner, tree.Root.Id, "remove-labels", labels: ["RAG:PUBLISH"]);
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Equal(["netwerk", "rag:space:unraid"], (await GetAsync(owner, tree.Vlan.Id)).Tags);

        var nothing = await OperateAsync(owner, tree.Root.Id, "remove-labels", labels: ["bestaat-niet"]);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, nothing.StatusCode);
    }

    [Fact]
    public async Task Undo_restores_untouched_pages_and_never_overwrites_a_page_edited_afterwards()
    {
        using var owner = await OwnerAsync();
        var tree = await TreeAsync(owner);
        var applied = await OperateAsync(owner, tree.Root.Id, "set-status", "Active");
        var operationId = (await applied.Content.ReadFromJsonAsync<BranchOperationResponse>())!.Id;

        // Someone edits Back-up after the operation.
        var backup = await GetAsync(owner, tree.Backup.Id);
        var edit = await SetupHelper.PutWithCsrfAsync(owner, $"/api/v1/pages/{backup.Id}",
            new UpdatePageRequest(backup.Title, "Nieuwe stappen.", backup.DocumentType, "Active", "Bijgewerkt"), backup.ETag);
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);

        var undo = await SetupHelper.PostWithCsrfAsync(owner, $"/api/v1/branch-operations/{operationId}/undo", new { });
        Assert.Equal(HttpStatusCode.OK, undo.StatusCode);
        var result = (await undo.Content.ReadFromJsonAsync<UndoBranchOperationResponse>())!;
        Assert.Equal((3, 1), (result.RestoredPageCount, result.SkippedPageCount));

        var vlan = await GetAsync(owner, tree.Vlan.Id);
        Assert.Equal(("Draft", 3L), (vlan.DocumentStatus, vlan.CurrentRevisionNumber));
        var edited = await GetAsync(owner, tree.Backup.Id);
        Assert.Equal(("Active", "Nieuwe stappen."), (edited.DocumentStatus, edited.Markdown));

        var again = await SetupHelper.PostWithCsrfAsync(owner, $"/api/v1/branch-operations/{operationId}/undo", new { });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        var history = (await owner.GetFromJsonAsync<BranchOperationListResponse>("/api/v1/branch-operations"))!.Items;
        Assert.NotNull(Assert.Single(history).UndoneAt);
        var audit = (await owner.GetFromJsonAsync<AdminAuditListResponse>("/api/v1/admin/audit-log?limit=50"))!.Items;
        Assert.Contains(audit, item => item.Action == "branch.operation_undone" && item.Summary.Contains("3 pagina's hersteld, 1 overgeslagen", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Only_editors_with_csrf_may_change_a_branch_and_invalid_requests_are_refused()
    {
        using var owner = await OwnerAsync();
        var root = await CreatePageAsync(owner, "Tak");
        using var editor = await MemberAsync(owner, "redacteur@itworx.test", "Editor");
        using var reader = await MemberAsync(owner, "lezer@itworx.test", "Reader");
        using var anonymous = Factory.CreateClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await OperateAsync(reader, root.Id, "set-status", "Active")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await OperateAsync(reader, root.Id, "set-status", "Active", preview: true)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/v1/branch-operations")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/branch-operations")).StatusCode);

        var noCsrf = await owner.PostAsJsonAsync("/api/v1/branch-operations", new BranchOperationRequest(root.Id, "set-status", "Active", null));
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        Assert.Equal("Draft", (await GetAsync(owner, root.Id)).DocumentStatus);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await OperateAsync(owner, root.Id, "verwijder-alles")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await OperateAsync(owner, root.Id, "set-status", "Gepubliceerd")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await OperateAsync(owner, root.Id, "set-status", "1")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await OperateAsync(owner, root.Id, "add-labels", labels: [])).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await OperateAsync(owner, Guid.NewGuid(), "set-status", "Active")).StatusCode);

        // An editor may do it.
        var applied = await OperateAsync(editor, root.Id, "set-status", "Active");
        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
        Assert.Equal("Active", (await GetAsync(owner, root.Id)).DocumentStatus);
    }

    [Fact]
    public async Task A_trashed_root_is_refused()
    {
        using var owner = await OwnerAsync();
        var tree = await TreeAsync(owner);

        var response = await OperateAsync(owner, tree.Trashed.Id, "set-status", "Active");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }
}

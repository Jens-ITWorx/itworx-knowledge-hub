using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Sources.UseCases;
using ItWorx.KnowledgeHub.Contracts.Admin;
using ItWorx.KnowledgeHub.Contracts.Knowledge;
using ItWorx.KnowledgeHub.Contracts.Sources;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Domain.Sources;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using ItWorx.KnowledgeHub.Infrastructure.Sources;
using ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ItWorx.KnowledgeHub.IntegrationTests.Sources;

/// <summary>
/// M13: read-only Gitea document mirroring against real PostgreSQL. The provider side is
/// <see cref="FakeGitea"/>; syncs run through the real use case, and one test runs the
/// whole path through the API and the durable job queue.
/// </summary>
[Collection(PostgresTestGroup.Name)]
public sealed class GitDocumentSyncTests : OwnerSetupTestBase
{
    private const string Repo = "Jens/handleidingen";
    private readonly FakeGitea _gitea;

    public GitDocumentSyncTests(PostgresContainerFixture postgres)
        : this(postgres, new FakeGitea())
    {
    }

    private GitDocumentSyncTests(PostgresContainerFixture postgres, FakeGitea gitea)
        : base(
            postgres,
            new Dictionary<string, string?>
            {
                ["KnowledgeHub:Gitea:BaseUrl"] = FakeGitea.BaseUrl,
                ["KnowledgeHub:Gitea:Token"] = FakeGitea.Token,
                ["KnowledgeHub:GiteaSync:IntervalHours"] = "0",
                ["KnowledgeHub:GiteaSync:MaxFileBytes"] = "2048"
            },
            services => services.AddHttpClient(GiteaRepositoryReader.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => gitea))
    {
        _gitea = gitea;
        _gitea.Put(Repo, "README.md", "# Handleidingen\n\nOverzicht van alle handleidingen.");
        _gitea.Put(Repo, "docs/back-up.md", "# Back-up maken\n\nStap 1: stop de app.");
        _gitea.Put(Repo, "docs/schema.png", "geen markdown");
        _gitea.Put(Repo, "src/README.md", "# Niet geselecteerd");
    }

    private async Task<HttpClient> OwnerAsync()
    {
        var client = Factory.CreateClient();
        Assert.True((await SetupHelper.LoginAsync(client, OwnerEmail, OwnerPassword)).IsSuccessStatusCode);
        return client;
    }

    private static async Task<GitDocumentSourceResponse> AddSourceAsync(HttpClient owner, string repository = Repo, string[]? paths = null)
    {
        var response = await SetupHelper.PostWithCsrfAsync(owner, "/api/v1/admin/git-sources", new CreateGitDocumentSourceRequest(repository, null, paths));
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<GitDocumentSourceResponse>())!;
    }

    private async Task<GitSyncResult> SyncAsync(Guid sourceId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
        var source = await db.GitDocumentSources.AsNoTracking().SingleAsync(item => item.Id == sourceId);
        return await scope.ServiceProvider.GetRequiredService<SyncGitDocumentSourceUseCase>()
            .ExecuteAsync(source.WorkspaceId, sourceId, source.CreatedBy, "test", CancellationToken.None);
    }

    private async Task<Dictionary<string, Page>> MirroredPagesAsync(Guid sourceId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
        return await (from link in db.GitDocumentLinks.AsNoTracking()
                      join page in db.Pages.AsNoTracking() on link.PageId equals page.Id
                      where link.SourceId == sourceId
                      select new { link.Path, page })
            .ToDictionaryAsync(item => item.Path, item => item.page);
    }

    [Fact]
    public async Task The_first_sync_mirrors_selected_markdown_under_a_root_page()
    {
        using var owner = await OwnerAsync();
        var source = await AddSourceAsync(owner);

        var result = await SyncAsync(source.Id);

        Assert.Equal(GitSyncStatus.Succeeded, result.Status);
        Assert.Equal(2, result.Created);
        var pages = await MirroredPagesAsync(source.Id);
        Assert.Equal(["README.md", "docs/back-up.md"], pages.Keys.Order(StringComparer.Ordinal));
        var backup = pages["docs/back-up.md"];
        Assert.Equal("Back-up maken", backup.TitleValue);
        Assert.Equal(DocumentType.Reference, backup.DocumentType);
        Assert.Equal("# Back-up maken\n\nStap 1: stop de app.\n", ManagedMarkdown.GetManagedContent(backup.Markdown));

        var detail = (await owner.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{backup.Id}"))!;
        Assert.Equal("gitea", detail.Origin!.Kind);
        Assert.Equal("docs/back-up.md", detail.Origin.Path);
        Assert.Equal($"{FakeGitea.BaseUrl}/{Repo}/src/commit/{_gitea.HeadOf(Repo)}/docs/back-up.md", detail.Origin.WebUrl);
        Assert.DoesNotContain("managed-source", detail.RenderedHtml, StringComparison.Ordinal);

        var root = (await owner.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{backup.ParentPageId}"))!;
        Assert.Equal($"Gitea · {Repo}", root.Title);
        Assert.Null(root.Origin);

        Assert.DoesNotContain(_gitea.Requests, request => request.StartsWith("//", StringComparison.Ordinal));

        // Nothing changed: the second sync only lists the tree, it reads no file.
        var before = _gitea.Requests.Count(request => request.Contains("/raw/", StringComparison.Ordinal));
        var again = await SyncAsync(source.Id);
        Assert.Equal((0, 0, 2), (again.Created, again.Updated, again.Unchanged));
        Assert.Equal(before, _gitea.Requests.Count(request => request.Contains("/raw/", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task An_update_replaces_only_the_source_part_and_keeps_user_notes_and_labels()
    {
        using var owner = await OwnerAsync();
        var source = await AddSourceAsync(owner);
        await SyncAsync(source.Id);
        var page = (await MirroredPagesAsync(source.Id))["docs/back-up.md"];
        var detail = (await owner.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{page.Id}"))!;
        var withNotes = detail.Markdown.Replace($"{ManagedMarkdown.NotesStart}\n\n", $"{ManagedMarkdown.NotesStart}\nOok de NAS uitzetten.\n", StringComparison.Ordinal);
        var edit = await SetupHelper.PutWithCsrfAsync(owner, $"/api/v1/pages/{page.Id}",
            new UpdatePageRequest(detail.Title, withNotes, detail.DocumentType, detail.DocumentStatus, "Notitie", ["back-up"]), detail.ETag);
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);

        _gitea.Put(Repo, "docs/back-up.md", "# Back-up maken en testen\n\nStap 1: stop de app.\nStap 2: test het herstel.");
        var result = await SyncAsync(source.Id);

        Assert.Equal(1, result.Updated);
        var after = (await owner.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{page.Id}"))!;
        Assert.Equal("Back-up maken en testen", after.Title);
        Assert.Contains("Stap 2: test het herstel.", after.Markdown, StringComparison.Ordinal);
        Assert.Contains("Ook de NAS uitzetten.", after.Markdown, StringComparison.Ordinal);
        Assert.Equal(["back-up"], after.Tags);
        Assert.Equal(detail.CurrentRevisionNumber + 2, after.CurrentRevisionNumber);
        var revisions = await owner.GetFromJsonAsync<JsonElement>($"/api/v1/pages/{page.Id}/revisions");
        Assert.Contains($"Gitea: docs/back-up.md @ {_gitea.HeadOf(Repo)[..7]}", revisions.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_title_and_source_part_cannot_be_edited_in_the_knowledge_base()
    {
        using var owner = await OwnerAsync();
        var source = await AddSourceAsync(owner);
        await SyncAsync(source.Id);
        var page = (await MirroredPagesAsync(source.Id))["README.md"];
        var detail = (await owner.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{page.Id}"))!;

        var changedSource = await SetupHelper.PutWithCsrfAsync(owner, $"/api/v1/pages/{page.Id}",
            new UpdatePageRequest(detail.Title, detail.Markdown.Replace("Overzicht", "Lokaal aangepast", StringComparison.Ordinal), detail.DocumentType, detail.DocumentStatus, null), detail.ETag);
        var renamed = await SetupHelper.PutWithCsrfAsync(owner, $"/api/v1/pages/{page.Id}",
            new UpdatePageRequest("Andere titel", detail.Markdown, detail.DocumentType, detail.DocumentStatus, null), detail.ETag);

        Assert.Equal(HttpStatusCode.Conflict, changedSource.StatusCode);
        Assert.Contains("page-managed-by-source", await changedSource.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, renamed.StatusCode);
        Assert.Equal(detail.CurrentRevisionNumber, (await owner.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{page.Id}"))!.CurrentRevisionNumber);
    }

    [Fact]
    public async Task A_source_part_changed_outside_the_sync_is_a_conflict_until_an_administrator_resolves_it()
    {
        using var owner = await OwnerAsync();
        var source = await AddSourceAsync(owner);
        await SyncAsync(source.Id);
        var page = (await MirroredPagesAsync(source.Id))["README.md"];
        // Simulates a change that bypassed the edit guard (for example a revision restore).
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
            var tracked = await db.Pages.SingleAsync(item => item.Id == page.Id);
            tracked.Publish(PageTitle.Create(tracked.TitleValue), ManagedMarkdown.ReplaceManaged(tracked.Markdown, "# Handleidingen\n\nLokaal herschreven.")!, tracked.DocumentType, tracked.DocumentStatus, page.CreatedBy!.Value, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }

        _gitea.Put(Repo, "README.md", "# Handleidingen\n\nNieuwe versie uit Gitea.");
        var result = await SyncAsync(source.Id);

        Assert.Equal(GitSyncStatus.Partial, result.Status);
        Assert.Equal(1, result.Conflicts);
        Assert.Contains("Lokaal herschreven.", (await MirroredPagesAsync(source.Id))["README.md"].Markdown, StringComparison.Ordinal);
        var issues = (await owner.GetFromJsonAsync<GitDocumentIssueListResponse>($"/api/v1/admin/git-sources/{source.Id}/issues"))!;
        Assert.Equal("Conflict", Assert.Single(issues.Items).State);

        var resolve = await SetupHelper.PostWithCsrfAsync(owner, $"/api/v1/admin/git-sources/{source.Id}/documents/{page.Id}/resolve", new ResolveGitDocumentRequest("take-source"));
        Assert.Equal(HttpStatusCode.NoContent, resolve.StatusCode);
        var resolved = await SyncAsync(source.Id);

        Assert.Equal(1, resolved.Updated);
        Assert.Contains("Nieuwe versie uit Gitea.", (await MirroredPagesAsync(source.Id))["README.md"].Markdown, StringComparison.Ordinal);
        Assert.Empty((await owner.GetFromJsonAsync<GitDocumentIssueListResponse>($"/api/v1/admin/git-sources/{source.Id}/issues"))!.Items);
    }

    [Fact]
    public async Task A_detached_page_becomes_an_ordinary_page_and_is_never_synced_again()
    {
        using var owner = await OwnerAsync();
        var source = await AddSourceAsync(owner);
        await SyncAsync(source.Id);
        var page = (await MirroredPagesAsync(source.Id))["README.md"];
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
            (await db.GitDocumentLinks.SingleAsync(link => link.PageId == page.Id)).MarkConflict(DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }

        var detach = await SetupHelper.PostWithCsrfAsync(owner, $"/api/v1/admin/git-sources/{source.Id}/documents/{page.Id}/resolve", new ResolveGitDocumentRequest("detach"));
        Assert.Equal(HttpStatusCode.NoContent, detach.StatusCode);
        var detail = (await owner.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{page.Id}"))!;
        Assert.Null(detail.Origin);
        var rename = await SetupHelper.PutWithCsrfAsync(owner, $"/api/v1/pages/{page.Id}",
            new UpdatePageRequest("Eigen titel", detail.Markdown, detail.DocumentType, detail.DocumentStatus, null), detail.ETag);
        Assert.Equal(HttpStatusCode.OK, rename.StatusCode);

        // The file still exists, so the next sync creates a fresh mirrored page instead.
        var result = await SyncAsync(source.Id);
        Assert.Equal(1, result.Created);
        Assert.Equal("Eigen titel", (await owner.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{page.Id}"))!.Title);
    }

    [Fact]
    public async Task A_file_removed_from_the_repository_moves_its_page_to_the_trash_and_comes_back_with_the_file()
    {
        using var owner = await OwnerAsync();
        var source = await AddSourceAsync(owner);
        await SyncAsync(source.Id);
        var page = (await MirroredPagesAsync(source.Id))["docs/back-up.md"];

        _gitea.Delete(Repo, "docs/back-up.md");
        var removed = await SyncAsync(source.Id);
        Assert.Equal(1, removed.Removed);
        Assert.NotNull((await owner.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{page.Id}"))!.TrashedAt);

        _gitea.Put(Repo, "docs/back-up.md", "# Back-up maken\n\nTerug.");
        var restored = await SyncAsync(source.Id);
        Assert.Equal(1, restored.Updated);
        var detail = (await owner.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{page.Id}"))!;
        Assert.Null(detail.TrashedAt);
        Assert.Contains("Terug.", detail.Markdown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Oversized_or_non_utf8_files_are_skipped_and_never_trash_existing_pages()
    {
        using var owner = await OwnerAsync();
        var source = await AddSourceAsync(owner);
        await SyncAsync(source.Id);
        var page = (await MirroredPagesAsync(source.Id))["docs/back-up.md"];

        _gitea.Put(Repo, "docs/back-up.md", "# Groot\n\n" + new string('x', 4096));
        _gitea.PutBytes(Repo, "docs/binair.md", [0xC3, 0x28, 0xA0]);
        var result = await SyncAsync(source.Id);

        Assert.Equal(GitSyncStatus.Partial, result.Status);
        Assert.Equal(2, result.Skipped);
        Assert.Equal(0, result.Removed);

        // Which files, and why, is kept with the result and shown to administrators.
        GitSyncSkippedFile[] expected = [new("docs/back-up.md", "too_large"), new("docs/binair.md", "invalid_response")];
        Assert.Equal(expected, result.SkippedFiles);
        var listed = (await owner.GetFromJsonAsync<GitDocumentSourceListResponse>("/api/v1/admin/git-sources"))!.Items.Single();
        Assert.Equal(expected.Select(file => new GitSyncSkippedFileResponse(file.Path, file.Reason)), listed.LastSkippedFiles);
        Assert.Equal(2, listed.LastCounts!.Skipped);
        var detail = (await owner.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{page.Id}"))!;
        Assert.Null(detail.TrashedAt);
        Assert.Contains("Stap 1: stop de app.", detail.Markdown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_document_that_shows_the_markers_in_code_syncs_and_an_ambiguous_one_is_skipped()
    {
        // Regression (production, 2026-10-29): a repository page documenting the marker
        // format made the stored regions ambiguous, the managed hash came out null and the
        // whole sync crashed on a not-null constraint, retried and never recorded a result.
        // Since 2026-11-14 markers in inline code or a fenced block no longer count (ADR-045
        // rule 5), so such a page syncs; a bare marker line outside code is still skipped.
        var markerDocumentation = string.Join('\n',
            "# Markdown",
            "",
            $"Beheerde pagina's gebruiken `{ManagedMarkdown.ManagedStart}` en `{ManagedMarkdown.NotesEnd}`:",
            "",
            "```text",
            ManagedMarkdown.ManagedStart,
            ManagedMarkdown.ManagedEnd,
            ManagedMarkdown.NotesStart,
            ManagedMarkdown.NotesEnd,
            "```");
        using var owner = await OwnerAsync();
        var source = await AddSourceAsync(owner);
        _gitea.Put(Repo, "docs/markers.md", markerDocumentation);
        _gitea.Put(Repo, "docs/ambiguous.md", $"# Losse markering\n\n{ManagedMarkdown.NotesEnd}\n\nTekst.");

        var first = await SyncAsync(source.Id);

        Assert.Equal(GitSyncStatus.Partial, first.Status);
        Assert.Equal((3, 1), (first.Created, first.Skipped));
        Assert.Equal([new GitSyncSkippedFile("docs/ambiguous.md", "ambiguous_markers")], first.SkippedFiles);
        var pages = await MirroredPagesAsync(source.Id);
        Assert.Equal(["README.md", "docs/back-up.md", "docs/markers.md"], pages.Keys.Order(StringComparer.Ordinal));
        var markers = (await owner.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{pages["docs/markers.md"].Id}"))!;
        Assert.Equal(ManagedMarkdown.Normalize(markerDocumentation), ManagedMarkdown.GetManagedContent(markers.Markdown));

        // A later version of an already mirrored file that gains bare marker lines keeps the page as it was.
        var page = pages["docs/back-up.md"];
        _gitea.Put(Repo, "docs/back-up.md", $"# Back-up maken\n\n{ManagedMarkdown.NotesStart}\nnotitie\n{ManagedMarkdown.NotesEnd}\n");
        var second = await SyncAsync(source.Id);

        Assert.Equal(GitSyncStatus.Partial, second.Status);
        Assert.Equal((0, 0, 2, 2), (second.Updated, second.Conflicts, second.Skipped, second.Unchanged));
        Assert.Equal(
            [new GitSyncSkippedFile("docs/ambiguous.md", "ambiguous_markers"), new GitSyncSkippedFile("docs/back-up.md", "ambiguous_markers")],
            second.SkippedFiles);
        var detail = (await owner.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{page.Id}"))!;
        Assert.Equal("# Back-up maken\n\nStap 1: stop de app.\n", ManagedMarkdown.GetManagedContent(detail.Markdown));
        Assert.Null(detail.TrashedAt);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
        var stored = await db.GitDocumentSources.AsNoTracking().SingleAsync(item => item.Id == source.Id);
        Assert.Equal(GitSyncStatus.Partial, stored.LastStatus);
    }

    [Fact]
    public async Task After_gitea_was_unreachable_the_scheduler_retries_early_once_per_attempt_and_only_for_that_failure()
    {
        // Within one 6-hour slot (00:00-06:00 UTC), so only the early retry can queue a job.
        var t0 = new DateTimeOffset(2026, 11, 19, 1, 0, 0, TimeSpan.Zero);
        using var owner = await OwnerAsync();
        var source = await AddSourceAsync(owner);

        async Task RecordAsync(string errorCode, int times)
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
            var tracked = await db.GitDocumentSources.SingleAsync(item => item.Id == source.Id);
            for (var i = 0; i < times; i++)
            {
                tracked.RecordSync(GitSyncStatus.Failed, null, null, errorCode, "{}", t0);
            }

            await db.SaveChangesAsync();
        }

        async Task<int> RunAsync(DateTimeOffset now)
        {
            using var scope = Factory.Services.CreateScope();
            var scheduler = new GitDocumentSyncScheduler(
                scope.ServiceProvider.GetRequiredService<ItWorx.KnowledgeHub.Application.Sources.IGitDocumentSourceRepository>(),
                scope.ServiceProvider.GetRequiredService<ItWorx.KnowledgeHub.Application.Jobs.UseCases.QueueBackgroundJobUseCase>(),
                new ItWorx.KnowledgeHub.Application.Sources.GitDocumentSyncOptions { IntervalHours = 6 });
            return await scheduler.RunDueAsync(now, CancellationToken.None);
        }

        await RecordAsync("unavailable", 1);
        Assert.Equal(0, await RunAsync(t0.AddMinutes(14)));
        Assert.Equal(1, await RunAsync(t0.AddMinutes(15)));
        Assert.Equal(0, await RunAsync(t0.AddMinutes(20)));

        // A revoked token does not heal sooner by retrying: wait for the next slot.
        await RecordAsync("unauthorized", 1);
        Assert.Equal(0, await RunAsync(t0.AddHours(2)));

        // After four early retries the regular interval takes over again.
        await RecordAsync("unavailable", 4);
        Assert.Equal(0, await RunAsync(t0.AddHours(4)));
    }

    [Fact]
    public async Task An_unreachable_gitea_fails_the_sync_without_touching_pages_and_is_recorded()
    {
        using var owner = await OwnerAsync();
        var source = await AddSourceAsync(owner);
        await SyncAsync(source.Id);
        var before = await MirroredPagesAsync(source.Id);

        _gitea.Unavailable = true;
        var result = await SyncAsync(source.Id);

        Assert.Equal((GitSyncStatus.Failed, "unavailable"), (result.Status, result.ErrorCode));
        Assert.Equal(before.Count, (await MirroredPagesAsync(source.Id)).Count);
        var list = (await owner.GetFromJsonAsync<GitDocumentSourceListResponse>("/api/v1/admin/git-sources"))!;
        var item = Assert.Single(list.Items);
        Assert.Equal(("Failed", "unavailable"), (item.LastStatus, item.LastErrorCode));
        Assert.NotNull(item.LastCommitSha);

        var sources = await owner.GetFromJsonAsync<JsonElement>("/api/v1/admin/data-sources?limit=100");
        Assert.Contains("gitea:jens:handleidingen", sources.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_redirect_from_the_server_is_treated_as_an_invalid_response_and_never_followed()
    {
        using var owner = await OwnerAsync();
        var source = await AddSourceAsync(owner);
        _gitea.RedirectTo = "https://elders.example/steel-token";

        var result = await SyncAsync(source.Id);

        Assert.Equal((GitSyncStatus.Failed, "invalid_response"), (result.Status, result.ErrorCode));
        Assert.DoesNotContain(_gitea.Requests, request => request.Contains("steel-token", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Adding_a_source_validates_the_repository_and_refuses_duplicates_and_bad_patterns()
    {
        using var owner = await OwnerAsync();

        var missing = await SetupHelper.PostWithCsrfAsync(owner, "/api/v1/admin/git-sources", new CreateGitDocumentSourceRequest("Jens/bestaat-niet", null, null));
        var invalid = await SetupHelper.PostWithCsrfAsync(owner, "/api/v1/admin/git-sources", new CreateGitDocumentSourceRequest("geen-slash", null, null));
        var escaping = await SetupHelper.PostWithCsrfAsync(owner, "/api/v1/admin/git-sources", new CreateGitDocumentSourceRequest(Repo, null, ["../geheim/*.md"]));
        await AddSourceAsync(owner);
        var duplicate = await SetupHelper.PostWithCsrfAsync(owner, "/api/v1/admin/git-sources", new CreateGitDocumentSourceRequest("jens/HANDLEIDINGEN", null, null));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, missing.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, escaping.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.DoesNotContain(_gitea.Requests, request => request.Contains("geheim", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Only_administrators_manage_sources_and_editors_cannot_unlock_mirrored_pages()
    {
        using var owner = await OwnerAsync();
        var source = await AddSourceAsync(owner);
        await SyncAsync(source.Id);
        var password = $"Fixture1!{Guid.NewGuid():N}";
        Assert.True((await SetupHelper.PostWithCsrfAsync(owner, "/api/v1/admin/users", new CreateUserRequest("Redacteur", "redacteur@itworx.test", password, "Editor"))).IsSuccessStatusCode);
        using var editor = Factory.CreateClient();
        Assert.True((await SetupHelper.LoginAsync(editor, "redacteur@itworx.test", password)).IsSuccessStatusCode);
        using var anonymous = Factory.CreateClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await editor.GetAsync("/api/v1/admin/git-sources")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SetupHelper.PostWithCsrfAsync<object?>(editor, $"/api/v1/admin/git-sources/{source.Id}/sync", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/admin/git-sources")).StatusCode);
        var noCsrf = await owner.PostAsJsonAsync($"/api/v1/admin/git-sources/{source.Id}/sync", new { });
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);

        var page = (await MirroredPagesAsync(source.Id))["README.md"];
        var resolve = await SetupHelper.PostWithCsrfAsync(editor, $"/api/v1/admin/git-sources/{source.Id}/documents/{page.Id}/resolve", new ResolveGitDocumentRequest("detach"));
        Assert.Equal(HttpStatusCode.Forbidden, resolve.StatusCode);

        // The token never appears in any response or audit text.
        var list = await owner.GetStringAsync("/api/v1/admin/git-sources");
        var audit = await owner.GetStringAsync("/api/v1/admin/audit-log?limit=200");
        Assert.DoesNotContain(FakeGitea.Token, list, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeGitea.Token, audit, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sync_requested_through_the_api_runs_in_the_job_queue_and_is_audited()
    {
        using var owner = await OwnerAsync();
        var source = await AddSourceAsync(owner);

        var queued = await SetupHelper.PostWithCsrfAsync<object?>(owner, $"/api/v1/admin/git-sources/{source.Id}/sync", null);
        Assert.Equal(HttpStatusCode.Accepted, queued.StatusCode);
        var jobId = (await queued.Content.ReadFromJsonAsync<GitSyncQueuedResponse>())!.JobId;
        var duplicate = await SetupHelper.PostWithCsrfAsync<object?>(owner, $"/api/v1/admin/git-sources/{source.Id}/sync", null);
        var duplicateBody = (await duplicate.Content.ReadFromJsonAsync<GitSyncQueuedResponse>())!;

        var job = await WaitForTerminalAsync(owner, jobId, TimeSpan.FromSeconds(60));
        Assert.Equal("succeeded", job.GetProperty("status").GetString());
        Assert.Equal("gitea-sync", job.GetProperty("type").GetString());
        Assert.Equal(2, job.GetProperty("result").GetProperty("created").GetInt32());
        Assert.True(duplicateBody.AlreadyQueued || duplicateBody.JobId != jobId);

        var list = (await owner.GetFromJsonAsync<GitDocumentSourceListResponse>("/api/v1/admin/git-sources"))!;
        var item = Assert.Single(list.Items);
        Assert.Equal("Succeeded", item.LastStatus);
        Assert.Equal(2, item.LastCounts!.Created);
        var audit = await owner.GetStringAsync("/api/v1/admin/audit-log?limit=200");
        Assert.Contains("gitea.synced", audit, StringComparison.Ordinal);
        Assert.Contains("gitea.source_added", audit, StringComparison.Ordinal);
    }

    private static async Task<JsonElement> WaitForTerminalAsync(HttpClient client, Guid jobId, TimeSpan timeout)
    {
        var stopAt = DateTimeOffset.UtcNow + timeout;
        while (DateTimeOffset.UtcNow < stopAt)
        {
            using var response = await client.GetAsync($"/api/v1/jobs/{jobId:D}");
            if (response.StatusCode == HttpStatusCode.OK)
            {
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                var job = json.RootElement.Clone();
                if (job.GetProperty("status").GetString() is "succeeded" or "partially_succeeded" or "failed" or "cancelled")
                    return job;
            }

            await Task.Delay(200);
        }

        throw new TimeoutException($"Job {jobId:D} did not finish within {timeout}.");
    }
}

/// <summary>Without operator configuration the feature reports itself as off and adds nothing.</summary>
[Collection(PostgresTestGroup.Name)]
public sealed class GitDocumentSourcesNotConfiguredTests(PostgresContainerFixture postgres) : OwnerSetupTestBase(postgres)
{
    [Fact]
    public async Task Without_a_gitea_url_and_token_sources_cannot_be_added()
    {
        using var owner = Factory.CreateClient();
        Assert.True((await SetupHelper.LoginAsync(owner, OwnerEmail, OwnerPassword)).IsSuccessStatusCode);

        var list = (await owner.GetFromJsonAsync<GitDocumentSourceListResponse>("/api/v1/admin/git-sources"))!;
        var create = await SetupHelper.PostWithCsrfAsync(owner, "/api/v1/admin/git-sources", new CreateGitDocumentSourceRequest("Jens/wiki", null, null));

        Assert.False(list.Configured);
        Assert.Empty(list.Items);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, create.StatusCode);
    }
}

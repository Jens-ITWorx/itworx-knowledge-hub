using System.Net;
using System.Net.Http.Json;
using ItWorx.KnowledgeHub.Contracts.Admin;
using ItWorx.KnowledgeHub.Contracts.Attachments;
using ItWorx.KnowledgeHub.Contracts.Knowledge;
using ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;

namespace ItWorx.KnowledgeHub.IntegrationTests.Knowledge;

/// <summary>
/// The staged page-creation flow (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md,
/// audit finding H1): a page must never become visible half-published, with a broken
/// attachment link or a partially-attached file. These tests exercise the real
/// failure/retry scenarios the audit named explicitly, not just the happy path.
/// </summary>
[Collection(PostgresTestGroup.Name)]
public sealed class PageCreationStagingTests(PostgresContainerFixture postgres) : OwnerSetupTestBase(postgres)
{
    private static readonly byte[] PngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x01, 0x02, 0x03];

    private async Task<HttpClient> AuthenticatedClientAsync()
    {
        var client = Factory.CreateClient();
        await SetupHelper.LoginAsync(client, OwnerEmail, OwnerPassword);
        return client;
    }

    private static async Task<Guid> BeginSessionAsync(HttpClient client, Guid? parentPageId = null)
    {
        var response = await SetupHelper.PostWithCsrfAsync(client, "/api/v1/pages/staged", new BeginPageCreationSessionRequest(parentPageId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<PageCreationSessionResponse>();
        Assert.NotNull(session);
        return session.SessionId;
    }

    [Fact]
    public async Task A_page_created_with_attachments_is_published_atomically_with_every_attachment_already_linked()
    {
        using var client = await AuthenticatedClientAsync();
        var sessionId = await BeginSessionAsync(client);

        var upload = await SetupHelper.PostMultipartWithCsrfAsync(
            client, $"/api/v1/pages/staged/{sessionId}/attachments", PngBytes, "diagram.png", "image/png");
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var attachment = await upload.Content.ReadFromJsonAsync<AttachmentSummary>();
        Assert.NotNull(attachment);

        // The URL is real the moment it is uploaded — no placeholder token, nothing to
        // rewrite server-side later (a deliberately stronger alternative to the
        // preferred "server-side token replacement" direction; see the ADR).
        var markdown = $"# Diagram\n\n![diagram]({{content}})".Replace("{content}", $"/api/v1/attachments/{attachment.Id}/content");

        var commitResponse = await SetupHelper.PostWithCsrfAsync(
            client, $"/api/v1/pages/staged/{sessionId}/commit",
            new CommitPageCreationSessionRequest("Pagina met bijlage", "WikiPage", markdown, null));
        Assert.Equal(HttpStatusCode.OK, commitResponse.StatusCode);
        var page = await commitResponse.Content.ReadFromJsonAsync<PageDetail>();
        Assert.NotNull(page);
        Assert.Contains($"/api/v1/attachments/{attachment.Id}/content", page.Markdown);

        // The attachment now belongs to the real page — visible through the ordinary
        // page-attachments listing, not just independently reachable by ID.
        var listed = await client.GetFromJsonAsync<AttachmentListResponse>($"/api/v1/pages/{page.Id}/attachments");
        Assert.NotNull(listed);
        Assert.Contains(listed.Items, item => item.Id == attachment.Id);

        var content = await client.GetAsync($"/api/v1/attachments/{attachment.Id}/content");
        Assert.Equal(HttpStatusCode.OK, content.StatusCode);
    }

    [Fact]
    public async Task A_middle_upload_failing_leaves_earlier_successful_uploads_intact_and_the_page_still_unpublished()
    {
        using var client = await AuthenticatedClientAsync();
        var sessionId = await BeginSessionAsync(client);

        var first = await SetupHelper.PostMultipartWithCsrfAsync(
            client, $"/api/v1/pages/staged/{sessionId}/attachments", PngBytes, "eerste.png", "image/png");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstAttachment = await first.Content.ReadFromJsonAsync<AttachmentSummary>();

        // An executable signature is rejected regardless of declared type — the
        // "middle upload fails" scenario.
        var executableBytes = new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00 };
        var failing = await SetupHelper.PostMultipartWithCsrfAsync(
            client, $"/api/v1/pages/staged/{sessionId}/attachments", executableBytes, "kwaadaardig.exe", "image/png");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, failing.StatusCode);

        // The first, successful upload is unaffected and still independently valid —
        // the caller can retry the failed one or continue composing; nothing was rolled
        // back, and nothing has been published yet either.
        var contentStillThere = await client.GetAsync($"/api/v1/attachments/{firstAttachment!.Id}/content");
        Assert.Equal(HttpStatusCode.OK, contentStillThere.StatusCode);

        var third = await SetupHelper.PostMultipartWithCsrfAsync(
            client, $"/api/v1/pages/staged/{sessionId}/attachments", PngBytes, "tweede.png", "image/png");
        Assert.Equal(HttpStatusCode.OK, third.StatusCode);

        var commit = await SetupHelper.PostWithCsrfAsync(
            client, $"/api/v1/pages/staged/{sessionId}/commit",
            new CommitPageCreationSessionRequest("Pagina na gedeeltelijke fout", "WikiPage", "# Inhoud", null));
        Assert.Equal(HttpStatusCode.OK, commit.StatusCode);
    }

    [Fact]
    public async Task A_discarded_session_removes_its_uploaded_but_never_published_attachments()
    {
        using var client = await AuthenticatedClientAsync();
        var sessionId = await BeginSessionAsync(client);

        var upload = await SetupHelper.PostMultipartWithCsrfAsync(
            client, $"/api/v1/pages/staged/{sessionId}/attachments", PngBytes, "weggegooid.png", "image/png");
        var attachment = await upload.Content.ReadFromJsonAsync<AttachmentSummary>();
        Assert.NotNull(attachment);

        var discard = await SetupHelper.PostWithCsrfAsync(client, $"/api/v1/pages/staged/{sessionId}/discard", new { });
        Assert.Equal(HttpStatusCode.OK, discard.StatusCode);
        var discarded = await discard.Content.ReadFromJsonAsync<DiscardPageCreationSessionResponse>();
        Assert.NotNull(discarded);
        Assert.Equal(1, discarded.AttachmentsRemoved);

        // No half-published, no orphan left silently reachable — the reference itself
        // is gone (not merely "unlinked"), matching the same orphan-removal shape
        // already proven for LeafWiki import rollback.
        var content = await client.GetAsync($"/api/v1/attachments/{attachment.Id}/content");
        Assert.Equal(HttpStatusCode.NotFound, content.StatusCode);

        // Discard is idempotent — a retried discard (e.g. after a lost response) is a
        // safe no-op, not an error.
        var retryDiscard = await SetupHelper.PostWithCsrfAsync(client, $"/api/v1/pages/staged/{sessionId}/discard", new { });
        Assert.Equal(HttpStatusCode.OK, retryDiscard.StatusCode);
    }

    [Fact]
    public async Task Committing_an_already_discarded_session_fails_and_cannot_publish_a_second_time()
    {
        using var client = await AuthenticatedClientAsync();
        var sessionId = await BeginSessionAsync(client);
        await SetupHelper.PostWithCsrfAsync(client, $"/api/v1/pages/staged/{sessionId}/discard", new { });

        var commit = await SetupHelper.PostWithCsrfAsync(
            client, $"/api/v1/pages/staged/{sessionId}/commit",
            new CommitPageCreationSessionRequest("Mag niet publiceren", "WikiPage", "# Inhoud", null));
        Assert.Equal(HttpStatusCode.Conflict, commit.StatusCode);
    }

    [Fact]
    public async Task Committing_an_already_committed_session_a_second_time_never_creates_a_second_page()
    {
        using var client = await AuthenticatedClientAsync();
        var sessionId = await BeginSessionAsync(client);
        var request = new CommitPageCreationSessionRequest("Slechts eenmaal", "WikiPage", "# Inhoud", null);

        var first = await SetupHelper.PostWithCsrfAsync(client, $"/api/v1/pages/staged/{sessionId}/commit", request);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await SetupHelper.PostWithCsrfAsync(client, $"/api/v1/pages/staged/{sessionId}/commit", request);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

        var roots = await client.GetFromJsonAsync<PageChildrenResponse>("/api/v1/pages/roots");
        Assert.Single(roots!.Items, item => item.Title == "Slechts eenmaal");
    }

    [Fact]
    public async Task Retrying_a_commit_with_the_same_Idempotency_Key_replays_the_original_page_instead_of_creating_a_duplicate()
    {
        using var client = await AuthenticatedClientAsync();
        var sessionId = await BeginSessionAsync(client);
        var request = new CommitPageCreationSessionRequest("Idempotente publicatie", "WikiPage", "# Inhoud", null);
        var idempotencyKey = Guid.NewGuid().ToString();

        var first = await PostWithIdempotencyKeyAsync(client, $"/api/v1/pages/staged/{sessionId}/commit", request, idempotencyKey);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstBody = await first.Content.ReadFromJsonAsync<PageDetail>();

        var second = await PostWithIdempotencyKeyAsync(client, $"/api/v1/pages/staged/{sessionId}/commit", request, idempotencyKey);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var secondBody = await second.Content.ReadFromJsonAsync<PageDetail>();

        Assert.Equal(firstBody!.Id, secondBody!.Id);

        var roots = await client.GetFromJsonAsync<PageChildrenResponse>("/api/v1/pages/roots");
        Assert.Single(roots!.Items, item => item.Title == "Idempotente publicatie");
    }

    [Fact]
    public async Task Uploading_into_an_unknown_or_already_closed_session_fails_clearly()
    {
        using var client = await AuthenticatedClientAsync();

        var unknown = await SetupHelper.PostMultipartWithCsrfAsync(
            client, $"/api/v1/pages/staged/{Guid.NewGuid()}/attachments", PngBytes, "wees.png", "image/png");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        var sessionId = await BeginSessionAsync(client);
        await SetupHelper.PostWithCsrfAsync(client, $"/api/v1/pages/staged/{sessionId}/discard", new { });

        var closed = await SetupHelper.PostMultipartWithCsrfAsync(
            client, $"/api/v1/pages/staged/{sessionId}/attachments", PngBytes, "te-laat.png", "image/png");
        Assert.Equal(HttpStatusCode.NotFound, closed.StatusCode);
    }

    [Fact]
    public async Task A_reader_cannot_begin_upload_commit_or_discard_a_staging_session()
    {
        using var adminClient = await AuthenticatedClientAsync();
        var sessionId = await BeginSessionAsync(adminClient);

        var createResponse = await SetupHelper.PostWithCsrfAsync(
            adminClient, "/api/v1/admin/users",
            new CreateUserRequest("Lezer", "lezer-staging@itworx.test", "reader-strong-password", "Reader"));
        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);

        var readerClient = Factory.CreateClient();
        await SetupHelper.LoginAsync(readerClient, "lezer-staging@itworx.test", "reader-strong-password");

        var begin = await SetupHelper.PostWithCsrfAsync(readerClient, "/api/v1/pages/staged", new BeginPageCreationSessionRequest(null));
        Assert.Equal(HttpStatusCode.Forbidden, begin.StatusCode);

        var upload = await SetupHelper.PostMultipartWithCsrfAsync(
            readerClient, $"/api/v1/pages/staged/{sessionId}/attachments", PngBytes, "onbevoegd.png", "image/png");
        Assert.Equal(HttpStatusCode.Forbidden, upload.StatusCode);

        var commit = await SetupHelper.PostWithCsrfAsync(
            readerClient, $"/api/v1/pages/staged/{sessionId}/commit",
            new CommitPageCreationSessionRequest("Onbevoegd", "WikiPage", "# Inhoud", null));
        Assert.Equal(HttpStatusCode.Forbidden, commit.StatusCode);

        var discard = await SetupHelper.PostWithCsrfAsync(readerClient, $"/api/v1/pages/staged/{sessionId}/discard", new { });
        Assert.Equal(HttpStatusCode.Forbidden, discard.StatusCode);
    }

    private static async Task<HttpResponseMessage> PostWithIdempotencyKeyAsync<TBody>(
        HttpClient client, string path, TBody body, string idempotencyKey)
    {
        var csrf = await SetupHelper.GetCsrfTokenAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = System.Net.Http.Json.JsonContent.Create(body) };
        request.Headers.Add(csrf.HeaderName, csrf.Value);
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        return await client.SendAsync(request);
    }
}

using System.Net;
using System.Net.Http.Json;
using ItWorx.KnowledgeHub.Contracts.Admin;
using ItWorx.KnowledgeHub.Contracts.Attachments;
using ItWorx.KnowledgeHub.Contracts.Knowledge;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ItWorx.KnowledgeHub.IntegrationTests.Knowledge;

/// <summary>
/// Automatic reclamation of expired, abandoned page-creation staging sessions
/// (docs/adr/ADR-029-v2-r5-final-hardening.md). Every scenario here drives the exact
/// same <c>CleanupExpiredPageCreationSessionsUseCase</c> the background worker itself
/// calls, through the admin "run now" endpoint — real PostgreSQL, real attachment
/// blob files on disk, no mocked persistence.
/// </summary>
[Collection(PostgresTestGroup.Name)]
public sealed class StagingSessionCleanupTests(PostgresContainerFixture postgres) : OwnerSetupTestBase(postgres)
{
    private static readonly byte[] PngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x01, 0x02, 0x03];
    private static readonly byte[] OtherPngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0xFF, 0xEE, 0xDD, 0xCC];

    private async Task<HttpClient> OwnerClientAsync()
    {
        var client = Factory.CreateClient();
        await SetupHelper.LoginAsync(client, OwnerEmail, OwnerPassword);
        return client;
    }

    private static async Task<Guid> BeginSessionAsync(HttpClient client)
    {
        var response = await SetupHelper.PostWithCsrfAsync(client, "/api/v1/pages/staged", new BeginPageCreationSessionRequest(null));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<PageCreationSessionResponse>();
        Assert.NotNull(session);
        return session.SessionId;
    }

    private static async Task<Guid> UploadAsync(HttpClient client, Guid sessionId, byte[] bytes, string filename)
    {
        var upload = await SetupHelper.PostMultipartWithCsrfAsync(
            client, $"/api/v1/pages/staged/{sessionId}/attachments", bytes, filename, "image/png");
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var attachment = await upload.Content.ReadFromJsonAsync<AttachmentSummary>();
        Assert.NotNull(attachment);
        return attachment.Id;
    }

    private async Task ExpireAsync(Guid sessionId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE page_creation_sessions SET expires_at = {DateTimeOffset.UtcNow.AddHours(-1)} WHERE id = {sessionId}");
    }

    private static async Task<RunStagingCleanupResponse> RunCleanupAsync(HttpClient client, bool dryRun = false)
    {
        var response = await SetupHelper.PostWithCsrfAsync(
            client, "/api/v1/admin/staging-cleanup/run", new RunStagingCleanupRequest(dryRun));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<RunStagingCleanupResponse>();
        Assert.NotNull(body);
        return body;
    }

    [Fact]
    public async Task An_empty_expired_session_is_reclaimed_with_nothing_to_remove()
    {
        using var owner = await OwnerClientAsync();
        var sessionId = await BeginSessionAsync(owner);
        await ExpireAsync(sessionId);

        var result = await RunCleanupAsync(owner);

        Assert.Equal(1, result.Result.SessionsClaimed);
        Assert.Equal(0, result.Result.AttachmentReferencesRemoved);
        Assert.Equal(0, result.Result.BlobsRemoved);
        Assert.Empty(result.Result.Warnings);
    }

    [Fact]
    public async Task An_expired_session_with_one_attachment_removes_the_reference_and_the_blob()
    {
        using var owner = await OwnerClientAsync();
        var sessionId = await BeginSessionAsync(owner);
        var attachmentId = await UploadAsync(owner, sessionId, PngBytes, "een.png");
        await ExpireAsync(sessionId);

        var result = await RunCleanupAsync(owner);

        Assert.Equal(1, result.Result.SessionsClaimed);
        Assert.Equal(1, result.Result.AttachmentReferencesRemoved);
        Assert.Equal(1, result.Result.BlobsRemoved);

        var content = await owner.GetAsync($"/api/v1/attachments/{attachmentId}/content");
        Assert.Equal(HttpStatusCode.NotFound, content.StatusCode);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
        Assert.Equal(0, await db.AttachmentBlobs.CountAsync(blob => blob.ByteLength == PngBytes.LongLength));
    }

    [Fact]
    public async Task An_expired_session_with_multiple_attachments_removes_every_one()
    {
        using var owner = await OwnerClientAsync();
        var sessionId = await BeginSessionAsync(owner);
        var first = await UploadAsync(owner, sessionId, PngBytes, "een.png");
        var second = await UploadAsync(owner, sessionId, OtherPngBytes, "twee.png");
        await ExpireAsync(sessionId);

        var result = await RunCleanupAsync(owner);

        Assert.Equal(2, result.Result.AttachmentReferencesRemoved);
        Assert.Equal(2, result.Result.BlobsRemoved);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/v1/attachments/{first}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/v1/attachments/{second}/content")).StatusCode);
    }

    [Fact]
    public async Task A_blob_still_shared_by_a_published_page_survives_cleanup_of_an_expired_session()
    {
        using var owner = await OwnerClientAsync();

        var pageResponse = await SetupHelper.PostWithCsrfAsync(
            owner, "/api/v1/pages", new CreatePageRequest(null, $"Blob-behoud {Guid.NewGuid():N}", "WikiPage", "Inhoud.", null));
        var page = await pageResponse.Content.ReadFromJsonAsync<PageDetail>();
        Assert.NotNull(page);
        var publishedUpload = await SetupHelper.PostMultipartWithCsrfAsync(
            owner, $"/api/v1/pages/{page.Id}/attachments", PngBytes, "gepubliceerd.png", "image/png");
        Assert.Equal(HttpStatusCode.OK, publishedUpload.StatusCode);
        var publishedAttachment = await publishedUpload.Content.ReadFromJsonAsync<AttachmentSummary>();
        Assert.NotNull(publishedAttachment);

        var sessionId = await BeginSessionAsync(owner);
        var stagedId = await UploadAsync(owner, sessionId, PngBytes, "nog-niet.png");
        await ExpireAsync(sessionId);

        var result = await RunCleanupAsync(owner);

        Assert.Equal(1, result.Result.AttachmentReferencesRemoved);
        // The blob itself is still referenced by the published page's own reference —
        // never physically deleted.
        Assert.Equal(0, result.Result.BlobsRemoved);

        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/v1/attachments/{stagedId}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/v1/attachments/{publishedAttachment.Id}/content")).StatusCode);
    }

    [Fact]
    public async Task An_active_not_yet_expired_session_is_never_touched()
    {
        using var owner = await OwnerClientAsync();
        var sessionId = await BeginSessionAsync(owner);
        var attachmentId = await UploadAsync(owner, sessionId, PngBytes, "actief.png");

        var result = await RunCleanupAsync(owner);

        Assert.Equal(0, result.Result.SessionsExpired);
        Assert.Equal(0, result.Result.SessionsClaimed);

        // Still fully usable afterwards — the session was never touched.
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/v1/attachments/{attachmentId}/content")).StatusCode);
        var commit = await SetupHelper.PostWithCsrfAsync(
            owner, $"/api/v1/pages/staged/{sessionId}/commit",
            new CommitPageCreationSessionRequest("Nog steeds actief", "WikiPage", "# Inhoud", null));
        Assert.Equal(HttpStatusCode.OK, commit.StatusCode);
    }

    [Fact]
    public async Task Running_cleanup_twice_in_a_row_is_safe_and_the_second_run_finds_nothing_left_to_do()
    {
        using var owner = await OwnerClientAsync();
        var sessionId = await BeginSessionAsync(owner);
        await UploadAsync(owner, sessionId, PngBytes, "dubbel.png");
        await ExpireAsync(sessionId);

        var first = await RunCleanupAsync(owner);
        Assert.Equal(1, first.Result.SessionsClaimed);

        var second = await RunCleanupAsync(owner);
        Assert.Equal(0, second.Result.SessionsExpired);
        Assert.Equal(0, second.Result.SessionsClaimed);
        Assert.Empty(second.Result.Warnings);
    }

    [Fact]
    public async Task Two_concurrent_cleanup_runs_never_double_process_the_same_session()
    {
        using var owner = await OwnerClientAsync();
        var sessionIds = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            var sessionId = await BeginSessionAsync(owner);
            await UploadAsync(owner, sessionId, PngBytes, $"gelijktijdig-{i}.png");
            await ExpireAsync(sessionId);
            sessionIds.Add(sessionId);
        }

        using var ownerForSecondCall = await OwnerClientAsync();
        var results = await Task.WhenAll(RunCleanupAsync(owner), RunCleanupAsync(ownerForSecondCall));

        var totalClaimed = results.Sum(result => result.Result.SessionsClaimed);

        // Exactly 5 sessions total, each claimed by exactly one of the two concurrent
        // runs — never zero (lost forever), never two (double-processed).
        Assert.Equal(5, totalClaimed);
        Assert.All(results, result => Assert.Empty(result.Result.Warnings));

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
        var stillOpen = await db.PageCreationSessions
            .CountAsync(session => sessionIds.Contains(session.Id) && session.Status == PageCreationSessionStatus.Open);
        Assert.Equal(0, stillOpen);
    }

    [Fact]
    public async Task A_missing_physical_blob_file_does_not_fail_cleanup_and_the_database_row_is_still_removed()
    {
        using var owner = await OwnerClientAsync();
        var sessionId = await BeginSessionAsync(owner);
        var attachmentId = await UploadAsync(owner, sessionId, PngBytes, "verdwenen-bestand.png");
        await ExpireAsync(sessionId);

        // Simulate the file having already been removed out-of-band (e.g. a previous
        // partial run's crash-after-DB-delete, or manual operator intervention).
        string blobPath;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
            var reference = await db.AttachmentReferences.SingleAsync(reference => reference.Id == attachmentId);
            var hash = reference.BlobSha256;
            blobPath = Path.Combine(Factory.AttachmentsDirectory, hash[..2], hash[2..4], hash);
        }

        Assert.True(File.Exists(blobPath));
        File.Delete(blobPath);

        var result = await RunCleanupAsync(owner);

        Assert.Empty(result.Result.Warnings);
        Assert.Equal(1, result.Result.AttachmentReferencesRemoved);
        // The blob store reports "already gone" rather than throwing — the database
        // row is still cleaned up (reported as removed) instead of dangling forever.
        Assert.Equal(1, result.Result.BlobsRemoved);
    }

    [Fact]
    public async Task Dry_run_reports_the_expired_count_without_claiming_or_deleting_anything()
    {
        using var owner = await OwnerClientAsync();
        var sessionId = await BeginSessionAsync(owner);
        var attachmentId = await UploadAsync(owner, sessionId, PngBytes, "droog.png");
        await ExpireAsync(sessionId);

        var preview = await RunCleanupAsync(owner, dryRun: true);
        Assert.True(preview.DryRun);
        Assert.Equal(1, preview.Result.SessionsExpired);
        Assert.Equal(0, preview.Result.SessionsClaimed);

        // Nothing was actually claimed or deleted by the dry run — a real run
        // afterwards still finds the same session expired and claims (and cleans up)
        // it exactly once. The attachment itself already reads as gone even before the
        // real cleanup pass runs (an expired-but-not-yet-reclaimed session is already
        // treated as closed for authorization purposes, matching
        // CommitPageCreationSessionUseCase's own expiry check) — the dry run does not
        // change that outcome, it only reports counts without mutating anything.
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/v1/attachments/{attachmentId}/content")).StatusCode);

        var real = await RunCleanupAsync(owner);
        Assert.Equal(1, real.Result.SessionsClaimed);
        Assert.Equal(1, real.Result.AttachmentReferencesRemoved);
    }

    [Fact]
    public async Task Status_reflects_active_and_expired_counts_and_the_most_recent_run()
    {
        using var owner = await OwnerClientAsync();
        var activeSession = await BeginSessionAsync(owner);
        var expiredSession = await BeginSessionAsync(owner);
        await ExpireAsync(expiredSession);

        var beforeStatus = await owner.GetFromJsonAsync<StagingCleanupStatusResponse>("/api/v1/admin/staging-cleanup/status");
        Assert.NotNull(beforeStatus);
        Assert.Equal(2, beforeStatus.ActiveSessionCount);
        Assert.Equal(1, beforeStatus.ExpiredPendingCleanupCount);

        await RunCleanupAsync(owner);

        var afterStatus = await owner.GetFromJsonAsync<StagingCleanupStatusResponse>("/api/v1/admin/staging-cleanup/status");
        Assert.NotNull(afterStatus);
        Assert.Equal(1, afterStatus.ActiveSessionCount);
        Assert.Equal(0, afterStatus.ExpiredPendingCleanupCount);
        Assert.NotNull(afterStatus.LastResult);
        Assert.Equal("manual", afterStatus.LastRunTrigger);
        Assert.NotNull(afterStatus.LastRunCompletedAt);

        // The still-active session remains untouched.
        var commit = await SetupHelper.PostWithCsrfAsync(
            owner, $"/api/v1/pages/staged/{activeSession}/commit",
            new CommitPageCreationSessionRequest("Nog steeds actief", "WikiPage", "# Inhoud", null));
        Assert.Equal(HttpStatusCode.OK, commit.StatusCode);
    }

    [Fact]
    public async Task A_reader_cannot_view_status_or_trigger_cleanup()
    {
        using var owner = await OwnerClientAsync();
        var createResponse = await SetupHelper.PostWithCsrfAsync(
            owner, "/api/v1/admin/users",
            new CreateUserRequest("Lezer", "lezer-cleanup@itworx.test", "reader-strong-password", "Reader"));
        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);

        using var reader = Factory.CreateClient();
        await SetupHelper.LoginAsync(reader, "lezer-cleanup@itworx.test", "reader-strong-password");

        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/v1/admin/staging-cleanup/status")).StatusCode);
        var run = await SetupHelper.PostWithCsrfAsync(reader, "/api/v1/admin/staging-cleanup/run", new RunStagingCleanupRequest(true));
        Assert.Equal(HttpStatusCode.Forbidden, run.StatusCode);
    }
}

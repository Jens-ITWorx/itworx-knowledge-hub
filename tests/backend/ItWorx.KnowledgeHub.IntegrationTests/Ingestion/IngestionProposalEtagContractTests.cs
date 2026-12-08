using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ItWorx.KnowledgeHub.Contracts.Ingestion;
using ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;

namespace ItWorx.KnowledgeHub.IntegrationTests.Ingestion;

[Collection(PostgresTestGroup.Name)]
public sealed class IngestionProposalEtagContractTests(PostgresContainerFixture postgres)
    : OwnerSetupTestBase(postgres, new Dictionary<string, string?> { ["IngestionProposal:Enabled"] = "true" })
{
    [Fact]
    public async Task Manual_create_upload_submit_uses_the_lowercase_etag_json_field()
    {
        using var client = Factory.CreateClient();
        await SetupHelper.LoginAsync(client, OwnerEmail, OwnerPassword);

        var createCsrf = await SetupHelper.GetCsrfTokenAsync(client);
        using var create = new HttpRequestMessage(HttpMethod.Post, "/api/v1/ingestion-proposals")
        {
            Content = JsonContent.Create(new CreateIngestionProposalRequest(
                "JSON ETag document", Guid.NewGuid().ToString(),
                new IngestionPublicationRequest("ETag contract document", "Original document in attachment", "Reference", "Draft", "CreatePage")))
        };
        create.Headers.Add(createCsrf.HeaderName, createCsrf.Value);
        create.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var created = await client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var proposalId = await ReadProposalIdAsync(created);
        var createETag = await ReadFrontendETagAsync(created);

        var uploadCsrf = await SetupHelper.GetCsrfTokenAsync(client);
        using var multipart = new MultipartFormDataContent();
        var file = new ByteArrayContent("Actual uploaded document bytes"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        multipart.Add(file, "file", "etag-document.txt");
        using var upload = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/ingestion-proposals/{proposalId}/sources")
        {
            Content = multipart
        };
        upload.Headers.Add(uploadCsrf.HeaderName, uploadCsrf.Value);
        upload.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        upload.Headers.TryAddWithoutValidation("If-Match", $"\"{createETag.Value}\"");

        // The browser reads `etag` from JSON and sends that value as If-Match. If
        // the API only emits `eTag`, this request reproduces the observed 412.
        using var uploaded = await client.SendAsync(upload);
        Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
        Assert.True(createETag.Found, "Create JSON must expose the frontend contract field `etag`.");
        var uploadETag = await ReadFrontendETagAsync(uploaded);
        Assert.True(uploadETag.Found, "Upload JSON must expose the frontend contract field `etag`.");

        var submitCsrf = await SetupHelper.GetCsrfTokenAsync(client);
        using var submit = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/ingestion-proposals/{proposalId}/submit")
        {
            Content = JsonContent.Create(new { })
        };
        submit.Headers.Add(submitCsrf.HeaderName, submitCsrf.Value);
        submit.Headers.TryAddWithoutValidation("If-Match", $"\"{uploadETag.Value}\"");
        using var submitted = await client.SendAsync(submit);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        Assert.True((await ReadFrontendETagAsync(submitted)).Found, "Submit JSON must expose the frontend contract field `etag`.");
        using var submittedJson = JsonDocument.Parse(await submitted.Content.ReadAsStringAsync());
        Assert.Equal("ReadyForReview", submittedJson.RootElement.GetProperty("status").GetString());
    }

    private static async Task<(bool Found, string Value)> ReadFrontendETagAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if (json.RootElement.TryGetProperty("etag", out var etag) && etag.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(etag.GetString()))
        {
            return (true, etag.GetString()!);
        }

        return (false, "undefined");
    }

    private static async Task<Guid> ReadProposalIdAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }
}

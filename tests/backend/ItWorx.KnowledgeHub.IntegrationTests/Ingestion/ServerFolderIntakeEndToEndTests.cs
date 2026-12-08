using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ItWorx.KnowledgeHub.Contracts.Automation;
using ItWorx.KnowledgeHub.Contracts.Ingestion;
using ItWorx.KnowledgeHub.Contracts.Knowledge;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ItWorx.KnowledgeHub.IntegrationTests.Ingestion;

/// <summary>
/// M10-A06 against the real Hub API: the server-folder intake CLI
/// (tools/server-document-intake) runs as a separate Node process against the real
/// application served on Kestrel and real PostgreSQL. A human publishes; the CLI never
/// can. Editorial changes in the Hub block overwriting, and the source stays unchanged.
/// </summary>
[Collection(PostgresTestGroup.Name)]
public sealed class ServerFolderIntakeEndToEndTests : OwnerSetupTestBase
{
    public ServerFolderIntakeEndToEndTests(PostgresContainerFixture postgres)
        : base(postgres, new Dictionary<string, string?> { ["IngestionProposal:Enabled"] = "true" })
    {
        Factory.UseKestrel(0);
    }

    private sealed record CliRun(int ExitCode, JsonElement Report, string StdErr);

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "tools", "server-document-intake", "intake.mjs")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    private string BaseUrl()
    {
        var server = Factory.Services.GetRequiredService<IServer>();
        return server.Features.Get<IServerAddressesFeature>()!.Addresses.First().TrimEnd('/');
    }

    private async Task<CliRun> RunCliAsync(string token, string source, string state, Guid parent)
    {
        var start = new ProcessStartInfo("node")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = RepositoryRoot(),
        };
        foreach (var argument in new[]
                 {
                     Path.Combine("tools", "server-document-intake", "intake.mjs"), "submit", "--source", source,
                     "--state", state, "--parent", parent.ToString(), "--apply"
                 })
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["KNOWLEDGE_HUB_BASE_URL"] = BaseUrl();
        start.Environment["KNOWLEDGE_HUB_TOKEN"] = token;
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(2));
        var output = await stdout;
        Assert.DoesNotContain(token, output, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(output);
        return new CliRun(process.ExitCode, document.RootElement.Clone(), await stderr);
    }

    private static string SourceDigest(string root)
    {
        using var hash = SHA256.Create();
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var bytes = File.ReadAllBytes(file);
            var header = System.Text.Encoding.UTF8.GetBytes($"{Path.GetRelativePath(root, file)}|{File.GetLastWriteTimeUtc(file).Ticks}|");
            hash.TransformBlock(header, 0, header.Length, null, 0);
            hash.TransformBlock(bytes, 0, bytes.Length, null, 0);
        }

        hash.TransformFinalBlock([], 0, 0);
        return Convert.ToHexString(hash.Hash!);
    }

    private static async Task<HttpResponseMessage> DecideAsync(HttpClient owner, Guid proposalId, string action, string etag)
    {
        var csrf = await SetupHelper.GetCsrfTokenAsync(owner);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/ingestion-proposals/{proposalId}/{action}")
        {
            Content = JsonContent.Create(new IngestionProposalDecisionRequest(null))
        };
        request.Headers.Add(csrf.HeaderName, csrf.Value);
        request.Headers.TryAddWithoutValidation("If-Match", etag);
        if (action == "publish")
        {
            request.Headers.Add("Idempotency-Key", $"publish-{proposalId}");
        }

        return await owner.SendAsync(request);
    }

    private static async Task<IngestionProposalDetail> ApproveAndPublishAsync(HttpClient owner, Guid proposalId)
    {
        using var current = await owner.GetAsync($"/api/v1/ingestion-proposals/{proposalId}");
        var detail = (await current.Content.ReadFromJsonAsync<IngestionProposalDetail>())!;
        Assert.Equal("ReadyForReview", detail.Status);
        using var approved = await DecideAsync(owner, proposalId, "approve", current.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        using var published = await DecideAsync(owner, proposalId, "publish", approved.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        return (await published.Content.ReadFromJsonAsync<IngestionProposalDetail>())!;
    }

    [Fact]
    public async Task The_cli_offers_reviewable_proposals_and_never_overwrites_editorial_changes()
    {
        using var owner = Factory.CreateClient();
        await SetupHelper.LoginAsync(owner, OwnerEmail, OwnerPassword);
        using var parentResponse = await SetupHelper.PostWithCsrfAsync(owner, "/api/v1/pages",
            new CreatePageRequest(null, "Servermap-intake", "WikiPage", "Doelmap.", null));
        var parent = (await parentResponse.Content.ReadFromJsonAsync<PageDetail>())!;
        using var account = await SetupHelper.PostWithCsrfAsync(owner, "/api/v1/service-accounts",
            new CreateServiceAccountRequest("Servermap-intake", "Synthetische staging", [Scopes.IngestionWrite, Scopes.PagesRead]));
        var token = (await account.Content.ReadFromJsonAsync<CreatedServiceAccountToken>())!.RawToken;

        var source = Directory.CreateTempSubdirectory("intake-e2e-source-").FullName;
        var state = Path.Combine(Directory.CreateTempSubdirectory("intake-e2e-state-").FullName, "state.json");
        File.WriteAllText(Path.Combine(source, "handleiding.md"), "# Handleiding back-up\n\nVersie 1.\n");
        var digest = SourceDigest(source);

        // 1. The CLI offers a proposal and completes its analysis; it cannot publish.
        var first = await RunCliAsync(token, source, state, parent.Id);
        Assert.True(first.ExitCode == 0, first.StdErr);
        var firstResult = first.Report.GetProperty("results")[0];
        Assert.Equal("proposed", firstResult.GetProperty("outcome").GetString());
        var proposalId = Guid.Parse(firstResult.GetProperty("proposalId").GetString()!);
        Assert.Equal(digest, SourceDigest(source));

        // 2. A rerun creates no second proposal.
        var repeat = await RunCliAsync(token, source, state, parent.Id);
        Assert.Equal("open", repeat.Report.GetProperty("results")[0].GetProperty("outcome").GetString());
        using (var scope = Factory.Services.CreateScope())
        {
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>().IngestionProposals.CountAsync());
        }

        // 3. A human approves and publishes; the CLI records the editorial baseline.
        var published = await ApproveAndPublishAsync(owner, proposalId);
        var pageId = published.PublishedPageId!.Value;
        var confirmed = await RunCliAsync(token, source, state, parent.Id);
        Assert.Equal("published", confirmed.Report.GetProperty("results")[0].GetProperty("outcome").GetString());
        var page = (await owner.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{pageId}"))!;
        Assert.Equal(parent.Id, page.ParentPageId);
        Assert.Contains("Versie 1.", page.Markdown, StringComparison.Ordinal);

        // 4. A source change becomes one update proposal bound to the page's ETag.
        File.WriteAllText(Path.Combine(source, "handleiding.md"), "# Handleiding back-up\n\nVersie 2.\n");
        var update = await RunCliAsync(token, source, state, parent.Id);
        var updateResult = update.Report.GetProperty("results")[0];
        Assert.Equal("update-proposed", updateResult.GetProperty("outcome").GetString());
        var updatePublished = await ApproveAndPublishAsync(owner, Guid.Parse(updateResult.GetProperty("proposalId").GetString()!));
        Assert.Equal(pageId, updatePublished.PublishedPageId);
        await RunCliAsync(token, source, state, parent.Id);
        page = (await owner.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{pageId}"))!;
        Assert.Contains("Versie 2.", page.Markdown, StringComparison.Ordinal);

        // 5. An editor changes the page in the Hub; a newer source version is not offered.
        using var edit = await SetupHelper.PutWithCsrfAsync(owner, $"/api/v1/pages/{pageId}",
            new UpdatePageRequest(page.Title, page.Markdown + "\nRedactionele aanvulling.", page.DocumentType, page.DocumentStatus, "Redactie."), page.ETag);
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        File.WriteAllText(Path.Combine(source, "handleiding.md"), "# Handleiding back-up\n\nVersie 3.\n");
        var digestBeforeConflict = SourceDigest(source);
        var conflict = await RunCliAsync(token, source, state, parent.Id);

        Assert.Equal(2, conflict.ExitCode);
        Assert.Equal("edited-in-hub", conflict.Report.GetProperty("results")[0].GetProperty("outcome").GetString());
        page = (await owner.GetFromJsonAsync<PageDetail>($"/api/v1/pages/{pageId}"))!;
        Assert.Contains("Redactionele aanvulling.", page.Markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("Versie 3.", page.Markdown, StringComparison.Ordinal);
        Assert.Equal(digestBeforeConflict, SourceDigest(source));
        using (var scope = Factory.Services.CreateScope())
        {
            Assert.Equal(2, await scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>().IngestionProposals.CountAsync());
        }
    }
}

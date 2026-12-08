using System.Net;
using System.Net.Http.Json;

namespace ItWorx.KnowledgeHub.Api.Tests;

/// <summary>
/// Unknown API paths must answer as an API (RFC 7807, 404), not with the SPA page.
/// Found in production on 2026-11-06: <c>/api/v1/does-not-exist</c> returned 200 HTML,
/// which a future API client such as the MCP server would misread as success.
/// </summary>
public sealed class ApiFallbackTests : IClassFixture<KnowledgeHubApiFactory>
{
    private readonly HttpClient _client;

    public ApiFallbackTests(KnowledgeHubApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Theory]
    [InlineData("/api/v1/does-not-exist")]
    [InlineData("/api/v1/auth/me")]
    [InlineData("/api/v2/pages")]
    [InlineData("/api")]
    public async Task Unknown_api_paths_return_a_404_problem(string path)
    {
        using var response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemBody>();
        Assert.Equal("https://itworx.dev/problems/not-found", problem!.Type);
        Assert.Equal(404, problem.Status);
        Assert.False(string.IsNullOrEmpty(problem.CorrelationId));
    }

    [Fact]
    public async Task Unknown_api_paths_are_404_for_other_methods_too()
    {
        using var response = await _client.PostAsync("/api/v1/does-not-exist", content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Known_api_routes_still_resolve()
    {
        // An existing, protected route keeps its own answer instead of the fallback 404.
        using var response = await _client.GetAsync("/api/v1/system/info");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("/knowledge/labels")]
    [InlineData("/apiary")]
    public async Task Client_routes_still_fall_back_to_the_spa(string path)
    {
        using var response = await _client.GetAsync(path);

        Assert.NotEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    private sealed record ProblemBody(string? Type, int? Status, string? CorrelationId);
}

using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ItWorx.KnowledgeHub.Api.Tests;

/// <summary>
/// How the built SPA and API requests are delivered (ADR-046): hashed assets cached for a
/// year and served precompressed, <c>index.html</c> always revalidated, and one log line per
/// API request that names the route template but never the concrete path or query.
/// </summary>
public sealed class StaticAssetDeliveryTests(StaticAssetDeliveryTests.Factory factory) : IClassFixture<StaticAssetDeliveryTests.Factory>
{
    private const string Script = "console.log('kennisbank');\n";

    [Fact]
    public async Task Hashed_assets_are_cached_for_a_year_and_served_as_brotli_when_accepted()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/assets/app-abc123.js");
        request.Headers.TryAddWithoutValidation("Accept-Encoding", "gzip, deflate, br");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("public, max-age=31536000, immutable", response.Headers.CacheControl?.ToString());
        Assert.Equal(["br"], response.Content.Headers.ContentEncoding);
        Assert.Contains("Accept-Encoding", response.Headers.Vary);
        Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
        await using var brotli = new BrotliStream(await response.Content.ReadAsStreamAsync(), CompressionMode.Decompress);
        using var reader = new StreamReader(brotli, Encoding.UTF8);
        Assert.Equal(Script, await reader.ReadToEndAsync());
    }

    [Fact]
    public async Task Gzip_and_identity_are_served_to_clients_that_ask_for_them()
    {
        using var client = factory.CreateClient();
        using var gzipRequest = new HttpRequestMessage(HttpMethod.Get, "/assets/app-abc123.js");
        gzipRequest.Headers.TryAddWithoutValidation("Accept-Encoding", "gzip, br;q=0");

        using var gzip = await client.SendAsync(gzipRequest);
        using var plain = await client.GetAsync("/assets/app-abc123.js");

        Assert.Equal(["gzip"], gzip.Content.Headers.ContentEncoding);
        await using var unzip = new GZipStream(await gzip.Content.ReadAsStreamAsync(), CompressionMode.Decompress);
        Assert.Equal(Script, await new StreamReader(unzip).ReadToEndAsync());
        Assert.Empty(plain.Content.Headers.ContentEncoding);
        Assert.Equal(Script, await plain.Content.ReadAsStringAsync());
        Assert.Equal("public, max-age=31536000, immutable", plain.Headers.CacheControl?.ToString());
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/index.html")]
    [InlineData("/knowledge/labels")]
    public async Task The_spa_page_is_always_revalidated(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
    }

    [Theory]
    [InlineData("/assets/removed-old.js")]
    [InlineData("/assets/app-abc123.js.br")]
    [InlineData("/assets/app-abc123.js.gz")]
    public async Task Missing_assets_and_raw_compressed_copies_are_404_not_the_spa_page(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.NotEqual("text/html", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Api_responses_are_never_compressed()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/does-not-exist");
        request.Headers.TryAddWithoutValidation("Accept-Encoding", "gzip, br");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(response.Content.Headers.ContentEncoding);
    }

    [Fact]
    public async Task Each_api_request_is_logged_with_its_route_template_status_and_duration_only()
    {
        using var client = factory.CreateClient();
        var pageId = Guid.NewGuid();
        factory.Logs.Clear();

        using var response = await client.GetAsync($"/api/v1/pages/{pageId}/attachments?q=geheim-zoekwoord");
        using var asset = await client.GetAsync("/assets/app-abc123.js");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var lines = factory.Logs.Where(entry => entry.Category.EndsWith("RequestTimingMiddleware", StringComparison.Ordinal)).ToList();
        var line = Assert.Single(lines);
        Assert.Equal(LogLevel.Information, line.Level);
        Assert.Matches(@"^HTTP GET /api/v1/pages/\{pageId:guid\}/attachments 401 in \d+(\.\d+)? ms$", line.Message);
        Assert.DoesNotContain(pageId.ToString(), line.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("geheim", line.Message, StringComparison.Ordinal);
    }

    public sealed class Factory : WebApplicationFactory<Program>
    {
        private readonly string webRoot = Directory.CreateTempSubdirectory("kh-webroot-").FullName;

        public ConcurrentQueue<(string Category, LogLevel Level, string Message)> Logs { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            Directory.CreateDirectory(Path.Combine(webRoot, "assets"));
            File.WriteAllText(Path.Combine(webRoot, "index.html"), "<!doctype html><title>Kennisbank</title>");
            var script = Path.Combine(webRoot, "assets", "app-abc123.js");
            File.WriteAllText(script, Script);
            File.WriteAllBytes(script + ".br", Compress(stream => new BrotliStream(stream, CompressionLevel.Optimal)));
            File.WriteAllBytes(script + ".gz", Compress(stream => new GZipStream(stream, CompressionLevel.Optimal)));

            builder.UseContentRoot(Path.Combine(KnowledgeHubApiFactory.FindRepositoryRoot().FullName, "src", "backend", "ItWorx.KnowledgeHub.Api"));
            builder.UseWebRoot(webRoot);
            builder.UseEnvironment("Test");
            builder.ConfigureLogging(logging => logging.AddProvider(new CapturingProvider(Logs)));
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && Directory.Exists(webRoot))
            {
                Directory.Delete(webRoot, recursive: true);
            }
        }

        private static byte[] Compress(Func<Stream, Stream> wrap)
        {
            using var output = new MemoryStream();
            using (var compressor = wrap(output))
            {
                compressor.Write(Encoding.UTF8.GetBytes(Script));
            }

            return output.ToArray();
        }
    }

    private sealed class CapturingProvider(ConcurrentQueue<(string, LogLevel, string)> logs) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, logs);

        public void Dispose()
        {
        }
    }

    private sealed class CapturingLogger(string category, ConcurrentQueue<(string, LogLevel, string)> logs) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            logs.Enqueue((category, logLevel, formatter(state, exception)));
    }
}

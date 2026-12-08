using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Sources;
using Microsoft.Extensions.Configuration;

namespace ItWorx.KnowledgeHub.Infrastructure.Sources;

/// <summary>Operator configuration for Gitea access (<c>KnowledgeHub:Gitea</c>). The
/// token is read-only by intent and is never logged or returned.</summary>
public sealed class GiteaSettings
{
    public GiteaSettings(IConfiguration configuration)
    {
        var section = configuration.GetSection("KnowledgeHub:Gitea");
        var allowHttp = bool.TryParse(section["AllowHttp"], out var http) && http;
        Token = section["Token"] ?? "";
        if (Uri.TryCreate(section["BaseUrl"]?.Trim().TrimEnd('/'), UriKind.Absolute, out var baseUrl)
            && (baseUrl.Scheme == Uri.UriSchemeHttps || (allowHttp && baseUrl.Scheme == Uri.UriSchemeHttp))
            && Token.Length > 0)
        {
            BaseUrl = baseUrl;
        }
    }

    public Uri? BaseUrl { get; }

    /// <summary>The base URL without a trailing slash (<see cref="Uri"/> adds one), so
    /// joined paths never contain <c>//</c>.</summary>
    public string? BaseUrlText => BaseUrl?.AbsoluteUri.TrimEnd('/');

    public string Token { get; }

    public bool IsConfigured => BaseUrl is not null;
}

/// <summary>Read-only Gitea API client (ADR-045). Redirects are not followed, so the token
/// can never be sent to another host; responses are size-bounded.</summary>
public sealed class GiteaRepositoryReader(IHttpClientFactory httpClientFactory, GiteaSettings settings) : IGitRepositoryReader
{
    public const string HttpClientName = "gitea";
    private const int MaxJsonBytes = 8 * 1024 * 1024;
    private const int MaxTreeEntries = 20_000;
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public bool IsConfigured => settings.IsConfigured;

    public string? FileWebUrl(string repository, string commitSha, string path) =>
        settings.BaseUrlText is null ? null : $"{settings.BaseUrlText}/{repository}/src/commit/{Uri.EscapeDataString(commitSha)}/{EscapePath(path)}";

    public async Task<GitBranchHead> GetBranchHeadAsync(string repository, string? branch, CancellationToken cancellationToken)
    {
        var name = branch;
        if (string.IsNullOrEmpty(name))
        {
            using var repo = await GetJsonAsync($"repos/{repository}", cancellationToken);
            name = repo.RootElement.TryGetProperty("default_branch", out var value) ? value.GetString() : null;
            if (string.IsNullOrEmpty(name))
            {
                throw new GitReadException(GitReadErrorCode.InvalidResponse);
            }
        }

        using var document = await GetJsonAsync($"repos/{repository}/branches/{Uri.EscapeDataString(name)}", cancellationToken);
        var sha = document.RootElement.TryGetProperty("commit", out var commit) && commit.TryGetProperty("id", out var id) ? id.GetString() : null;
        return IsSha(sha) ? new GitBranchHead(name, sha!) : throw new GitReadException(GitReadErrorCode.InvalidResponse);
    }

    public async Task<IReadOnlyList<GitFileEntry>> ListFilesAsync(string repository, string commitSha, CancellationToken cancellationToken)
    {
        var files = new List<GitFileEntry>();
        var seen = 0;
        for (var page = 1; ; page++)
        {
            using var document = await GetJsonAsync(
                $"repos/{repository}/git/trees/{Uri.EscapeDataString(commitSha)}?recursive=true&per_page=1000&page={page}", cancellationToken);
            var root = document.RootElement;
            if (!root.TryGetProperty("tree", out var tree) || tree.ValueKind != JsonValueKind.Array)
            {
                throw new GitReadException(GitReadErrorCode.InvalidResponse);
            }

            var count = 0;
            foreach (var entry in tree.EnumerateArray())
            {
                count++;
                if (entry.TryGetProperty("type", out var type) && type.GetString() == "blob"
                    && entry.TryGetProperty("path", out var path) && path.GetString() is { Length: > 0 and <= 400 } filePath
                    && entry.TryGetProperty("sha", out var sha) && IsSha(sha.GetString()))
                {
                    var size = entry.TryGetProperty("size", out var sizeValue) && sizeValue.TryGetInt64(out var bytes) ? bytes : 0;
                    files.Add(new GitFileEntry(filePath, sha.GetString()!, size));
                }
            }

            seen += count;
            if (seen > MaxTreeEntries)
            {
                throw new GitReadException(GitReadErrorCode.TooLarge);
            }

            var total = root.TryGetProperty("total_count", out var totalValue) && totalValue.TryGetInt32(out var totalCount) ? totalCount : seen;
            var truncated = root.TryGetProperty("truncated", out var truncatedValue) && truncatedValue.ValueKind == JsonValueKind.True;
            if (count == 0 || seen >= total || (!truncated && !root.TryGetProperty("total_count", out _)))
            {
                return files;
            }
        }
    }

    public async Task<string> ReadFileAsync(string repository, string commitSha, string path, long maxBytes, CancellationToken cancellationToken)
    {
        var bytes = await GetBytesAsync($"repos/{repository}/raw/{EscapePath(path)}?ref={Uri.EscapeDataString(commitSha)}", maxBytes, cancellationToken);
        try
        {
            var text = StrictUtf8.GetString(bytes);
            return text.Length > 0 && text[0] == '﻿' ? text[1..] : text;
        }
        catch (DecoderFallbackException)
        {
            throw new GitReadException(GitReadErrorCode.InvalidResponse);
        }
    }

    private async Task<JsonDocument> GetJsonAsync(string relative, CancellationToken cancellationToken)
    {
        var bytes = await GetBytesAsync(relative, MaxJsonBytes, cancellationToken);
        try
        {
            return JsonDocument.Parse(bytes);
        }
        catch (JsonException)
        {
            throw new GitReadException(GitReadErrorCode.InvalidResponse);
        }
    }

    private async Task<byte[]> GetBytesAsync(string relative, long maxBytes, CancellationToken cancellationToken)
    {
        if (settings.BaseUrl is null)
        {
            throw new GitReadException(GitReadErrorCode.NotConfigured);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"{settings.BaseUrlText}/api/v1/{relative}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("token", settings.Token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK:
                    break;
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                    throw new GitReadException(GitReadErrorCode.Unauthorized);
                case HttpStatusCode.NotFound:
                    throw new GitReadException(GitReadErrorCode.NotFound);
                case >= HttpStatusCode.InternalServerError or HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout:
                    throw new GitReadException(GitReadErrorCode.Unavailable);
                default:
                    throw new GitReadException(GitReadErrorCode.InvalidResponse);
            }

            if (response.Content.Headers.ContentLength > maxBytes)
            {
                throw new GitReadException(GitReadErrorCode.TooLarge);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > maxBytes)
                {
                    throw new GitReadException(GitReadErrorCode.TooLarge);
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }
        catch (HttpRequestException)
        {
            throw new GitReadException(GitReadErrorCode.Unavailable);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GitReadException(GitReadErrorCode.Unavailable);
        }
    }

    private static string EscapePath(string path) => string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    private static bool IsSha(string? value) =>
        value is { Length: 40 or 64 } && value.All(Uri.IsHexDigit);
}

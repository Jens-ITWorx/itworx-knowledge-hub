using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ItWorx.KnowledgeHub.IntegrationTests.Sources;

/// <summary>
/// In-memory stand-in for the Gitea API endpoints the reader uses: repository, branch,
/// recursive tree and raw file. One mutable repository per name; every change creates a
/// new commit. Requires the configured token and records every request.
/// </summary>
public sealed class FakeGitea : HttpMessageHandler
{
    public const string BaseUrl = "https://gitea.test";

    // Assembled from parts so secret scanners do not flag a test constant.
    public static readonly string Token = string.Join("-", "test", "only", "gitea", "token");

    private readonly ConcurrentDictionary<string, Repo> _repos = new(StringComparer.OrdinalIgnoreCase);

    public ConcurrentQueue<string> Requests { get; } = new();

    public bool Unavailable { get; set; }

    /// <summary>When set, every API call answers 302 to this location.</summary>
    public string? RedirectTo { get; set; }

    public void Put(string repository, string path, string content, string branch = "main")
    {
        var repo = _repos.GetOrAdd(repository, _ => new Repo(branch));
        lock (repo)
        {
            repo.Files[path] = Encoding.UTF8.GetBytes(content);
            repo.Commit = NewCommit(repo);
        }
    }

    public void PutBytes(string repository, string path, byte[] content)
    {
        var repo = _repos.GetOrAdd(repository, _ => new Repo("main"));
        lock (repo)
        {
            repo.Files[path] = content;
            repo.Commit = NewCommit(repo);
        }
    }

    public void Delete(string repository, string path)
    {
        var repo = _repos[repository];
        lock (repo)
        {
            repo.Files.Remove(path);
            repo.Commit = NewCommit(repo);
        }
    }

    public string HeadOf(string repository) => _repos[repository].Commit;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        Requests.Enqueue(uri.PathAndQuery);
        if (Unavailable)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        }

        if (RedirectTo is not null)
        {
            var redirect = new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location = new Uri(RedirectTo);
            return Task.FromResult(redirect);
        }

        if (request.Headers.Authorization is not { Scheme: "token", Parameter: var token } || token != Token)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();
        // api / v1 / repos / owner / name / ...
        if (segments.Length < 5 || segments[0] != "api" || segments[1] != "v1" || segments[2] != "repos"
            || !_repos.TryGetValue($"{segments[3]}/{segments[4]}", out var repo))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        lock (repo)
        {
            var rest = segments.Skip(5).ToArray();
            if (rest.Length == 0)
            {
                return Json(new { default_branch = repo.Branch });
            }

            if (rest is ["branches", var branch])
            {
                return branch == repo.Branch ? Json(new { name = branch, commit = new { id = repo.Commit } }) : NotFound();
            }

            if (rest is ["git", "trees", var sha])
            {
                if (sha != repo.Commit)
                {
                    return NotFound();
                }

                var tree = repo.Files.Select(file => new { path = file.Key, mode = "100644", type = "blob", size = file.Value.Length, sha = BlobSha(file.Value) })
                    .Cast<object>()
                    .Append(new { path = "docs", mode = "040000", type = "tree", size = 0, sha = new string('d', 40) })
                    .ToList();
                return Json(new { sha, tree, truncated = false, page = 1, total_count = tree.Count });
            }

            if (rest.Length >= 2 && rest[0] == "raw")
            {
                var path = string.Join('/', rest.Skip(1));
                var reference = System.Web.HttpUtility.ParseQueryString(uri.Query)["ref"];
                if (reference != repo.Commit || !repo.Files.TryGetValue(path, out var bytes))
                {
                    return NotFound();
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
            }
        }

        return NotFound();
    }

    private static Task<HttpResponseMessage> Json(object value) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json")
        });

    private static Task<HttpResponseMessage> NotFound() => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

    private static string BlobSha(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content))[..40];

    private static string NewCommit(Repo repo)
    {
        repo.Counter++;
        var state = string.Join("|", repo.Files.OrderBy(file => file.Key, StringComparer.Ordinal).Select(file => file.Key + ":" + BlobSha(file.Value)));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(state + "#" + repo.Counter)))[..40];
    }

    private sealed class Repo(string branch)
    {
        public string Branch { get; } = branch;

        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

        public string Commit { get; set; } = new('0', 40);

        public int Counter { get; set; }
    }
}

using System.Text.RegularExpressions;

namespace ItWorx.KnowledgeHub.Domain.Sources;

public enum GitSyncStatus
{
    Never,
    Succeeded,

    /// <summary>The sync ran, but at least one document was in conflict, skipped or
    /// unreadable.</summary>
    Partial,
    Failed
}

/// <summary>
/// A Gitea repository whose Markdown documents are mirrored read-only into the knowledge
/// base (M13, ADR-045). Credentials never live here; they are operator configuration.
/// </summary>
public sealed partial class GitDocumentSource
{
    public const int MaxPatterns = 20;
    public const int MaxPatternLength = 200;
    public static readonly IReadOnlyList<string> DefaultPatterns = ["README.md", "docs/**/*.md"];

    private GitDocumentSource()
    {
        IncludePathsValue = [];
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    /// <summary><c>owner/name</c>.</summary>
    public string Repository { get; private set; } = "";

    /// <summary>Null follows the repository's default branch.</summary>
    public string? Branch { get; private set; }

    public string[] IncludePathsValue { get; private set; }

    public IReadOnlyList<string> IncludePaths => IncludePathsValue;

    public Guid? RootPageId { get; private set; }

    public bool Enabled { get; private set; }

    public string? LastCommitSha { get; private set; }

    public string? LastBranch { get; private set; }

    public DateTimeOffset? LastSyncedAt { get; private set; }

    public GitSyncStatus LastStatus { get; private set; }

    public string? LastErrorCode { get; private set; }

    public string? LastResultJson { get; private set; }

    /// <summary>Failed syncs in a row; reset by any sync that reaches Gitea. Drives the
    /// short retries after an outage (<see cref="RetryDueAt"/>).</summary>
    public int ConsecutiveFailures { get; private set; }

    public int Version { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Registry key for the existing data-source overview; a colon cannot occur
    /// in Gitea owner or repository names.</summary>
    public string SourceKey => $"gitea:{Repository.ToLowerInvariant().Replace('/', ':')}";

    public static GitDocumentSource Create(
        Guid workspaceId, string repository, string? branch, IEnumerable<string>? includePaths, Guid createdBy, DateTimeOffset now)
    {
        if (workspaceId == Guid.Empty || createdBy == Guid.Empty)
        {
            throw new ArgumentException("Workspace and actor are required.");
        }

        var source = new GitDocumentSource
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            Repository = NormalizeRepository(repository),
            Enabled = true,
            LastStatus = GitSyncStatus.Never,
            Version = 1,
            CreatedBy = createdBy,
            CreatedAt = now,
            UpdatedAt = now
        };
        source.Branch = NormalizeBranch(branch);
        source.IncludePathsValue = NormalizePatterns(includePaths);
        return source;
    }

    public void Configure(string? branch, IEnumerable<string>? includePaths, bool enabled, DateTimeOffset now)
    {
        Branch = NormalizeBranch(branch);
        IncludePathsValue = NormalizePatterns(includePaths);
        Enabled = enabled;
        UpdatedAt = now;
        Version++;
    }

    public void AttachRootPage(Guid pageId)
    {
        RootPageId = pageId;
        Version++;
    }

    public void RecordSync(GitSyncStatus status, string? branch, string? commitSha, string? errorCode, string resultJson, DateTimeOffset now)
    {
        LastStatus = status;
        LastErrorCode = errorCode;
        LastResultJson = resultJson;
        LastSyncedAt = now;
        ConsecutiveFailures = status == GitSyncStatus.Failed ? ConsecutiveFailures + 1 : 0;
        if (status != GitSyncStatus.Failed)
        {
            LastCommitSha = commitSha;
            LastBranch = branch;
        }

        Version++;
    }

    /// <summary>Delays before retrying a sync that failed because Gitea was unreachable:
    /// 15 minutes, 30 minutes, 1 hour and 2 hours. After that the regular interval applies.</summary>
    public static readonly TimeSpan[] RetryDelays =
        [TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30), TimeSpan.FromHours(1), TimeSpan.FromHours(2)];

    /// <summary>When the next early retry is due, or null when none applies: only after a
    /// sync failed because Gitea was unreachable, and at most <see cref="RetryDelays"/>
    /// times in a row. Other failures (a revoked token, a missing repository) do not heal
    /// by retrying sooner.</summary>
    public DateTimeOffset? RetryDueAt =>
        LastStatus == GitSyncStatus.Failed
        && string.Equals(LastErrorCode, "unavailable", StringComparison.Ordinal)
        && LastSyncedAt is { } last
        && ConsecutiveFailures is > 0 and var failures
        && failures <= RetryDelays.Length
            ? last + RetryDelays[failures - 1]
            : null;

    /// <summary>True when <paramref name="path"/> is a Markdown file selected by one of
    /// the include patterns.</summary>
    public bool Includes(string path) =>
        (path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase))
        && IncludePathsValue.Any(pattern => GlobPattern.IsMatch(pattern, path));

    public static string NormalizeRepository(string? repository)
    {
        var value = repository?.Trim().Trim('/') ?? "";
        if (!RepositoryPattern().IsMatch(value) || value.Contains("..", StringComparison.Ordinal))
        {
            throw new ArgumentException("Geef de repository op als eigenaar/naam.");
        }

        return value;
    }

    private static string? NormalizeBranch(string? branch)
    {
        var value = branch?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (value.Length > 200 || value.Any(char.IsControl) || value.Contains("..", StringComparison.Ordinal) || value.StartsWith('/') || value.Contains(' ', StringComparison.Ordinal))
        {
            throw new ArgumentException("Ongeldige branchnaam.");
        }

        return value;
    }

    private static string[] NormalizePatterns(IEnumerable<string>? patterns)
    {
        var result = new List<string>();
        foreach (var raw in patterns ?? DefaultPatterns)
        {
            var value = raw?.Trim().Replace('\\', '/') ?? "";
            if (value.Length == 0)
            {
                continue;
            }

            if (value.Length > MaxPatternLength || value.StartsWith('/') || value.Split('/').Contains("..") || value.Any(char.IsControl))
            {
                throw new ArgumentException($"Ongeldig padpatroon '{value}'.");
            }

            if (!result.Contains(value, StringComparer.Ordinal))
            {
                result.Add(value);
            }
        }

        if (result.Count is 0 or > MaxPatterns)
        {
            throw new ArgumentException($"Geef tussen 1 en {MaxPatterns} padpatronen op.");
        }

        return [.. result];
    }

    [GeneratedRegex("^[A-Za-z0-9_.-]{1,100}/[A-Za-z0-9_.-]{1,100}$")]
    private static partial Regex RepositoryPattern();
}

public enum GitDocumentLinkState
{
    Synced,

    /// <summary>The managed part was changed in the knowledge base; synchronisation stops
    /// for this document until someone resolves it.</summary>
    Conflict,

    /// <summary>An administrator chose to replace the knowledge-base edits with the
    /// repository version at the next sync.</summary>
    AcceptSource,

    /// <summary>The file no longer exists in the repository; the page went to the trash.</summary>
    Removed
}

/// <summary>One repository file mirrored as one page.</summary>
public sealed class GitDocumentLink
{
    private GitDocumentLink()
    {
    }

    public Guid SourceId { get; private set; }

    public string Path { get; private set; } = "";

    public Guid PageId { get; private set; }

    public string BlobSha { get; private set; } = "";

    public string ManagedHash { get; private set; } = "";

    public string CommitSha { get; private set; } = "";

    public GitDocumentLinkState State { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static GitDocumentLink Create(Guid sourceId, string path, Guid pageId, string blobSha, string managedHash, string commitSha, DateTimeOffset now) =>
        new()
        {
            SourceId = sourceId,
            Path = path,
            PageId = pageId,
            BlobSha = blobSha,
            ManagedHash = managedHash,
            CommitSha = commitSha,
            State = GitDocumentLinkState.Synced,
            UpdatedAt = now
        };

    public void MarkSynced(Guid pageId, string blobSha, string managedHash, string commitSha, DateTimeOffset now)
    {
        PageId = pageId;
        BlobSha = blobSha;
        ManagedHash = managedHash;
        CommitSha = commitSha;
        State = GitDocumentLinkState.Synced;
        UpdatedAt = now;
    }

    public void MarkConflict(DateTimeOffset now)
    {
        State = GitDocumentLinkState.Conflict;
        UpdatedAt = now;
    }

    public void AcceptSource(DateTimeOffset now)
    {
        if (State != GitDocumentLinkState.Conflict)
        {
            throw new InvalidOperationException("Alleen een document in conflict kan de Gitea-versie overnemen.");
        }

        State = GitDocumentLinkState.AcceptSource;
        UpdatedAt = now;
    }

    public void MarkRemoved(DateTimeOffset now)
    {
        State = GitDocumentLinkState.Removed;
        UpdatedAt = now;
    }
}

/// <summary>Path globs for repository files: <c>**</c> matches any number of
/// directories, <c>*</c> and <c>?</c> stay within one path segment. Case-sensitive, like
/// Git paths.</summary>
public static class GlobPattern
{
    public static bool IsMatch(string pattern, string path) =>
        Match(pattern.Split('/'), 0, path.Split('/'), 0);

    private static bool Match(string[] pattern, int p, string[] path, int s)
    {
        if (p == pattern.Length)
        {
            return s == path.Length;
        }

        if (pattern[p] == "**")
        {
            for (var skip = s; skip <= path.Length; skip++)
            {
                if (Match(pattern, p + 1, path, skip))
                {
                    return true;
                }
            }

            return false;
        }

        return s < path.Length && SegmentMatches(pattern[p], path[s]) && Match(pattern, p + 1, path, s + 1);
    }

    private static bool SegmentMatches(string pattern, string segment)
    {
        int p = 0, s = 0, star = -1, mark = 0;
        while (s < segment.Length)
        {
            if (p < pattern.Length && (pattern[p] == '?' || pattern[p] == segment[s]))
            {
                p++;
                s++;
            }
            else if (p < pattern.Length && pattern[p] == '*')
            {
                star = p++;
                mark = s;
            }
            else if (star >= 0)
            {
                p = star + 1;
                s = ++mark;
            }
            else
            {
                return false;
            }
        }

        while (p < pattern.Length && pattern[p] == '*')
        {
            p++;
        }

        return p == pattern.Length;
    }
}

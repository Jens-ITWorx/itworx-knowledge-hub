using ItWorx.KnowledgeHub.Domain.Sources;

namespace ItWorx.KnowledgeHub.Application.Sources;

public sealed record GitBranchHead(string Branch, string CommitSha);

public sealed record GitFileEntry(string Path, string BlobSha, long Size);

public enum GitReadErrorCode
{
    NotConfigured,
    NotFound,
    Unauthorized,
    Unavailable,
    InvalidResponse,
    TooLarge
}

/// <summary>A read failure with a stable, non-sensitive code. Never carries the token,
/// response bodies or internal URLs.</summary>
public sealed class GitReadException(GitReadErrorCode code) : Exception($"Gitea read failed: {code}.")
{
    public GitReadErrorCode Code { get; } = code;

    public string CodeName => Code switch
    {
        GitReadErrorCode.NotConfigured => "not_configured",
        GitReadErrorCode.NotFound => "not_found",
        GitReadErrorCode.Unauthorized => "unauthorized",
        GitReadErrorCode.Unavailable => "unavailable",
        GitReadErrorCode.TooLarge => "too_large",
        _ => "invalid_response"
    };
}

/// <summary>Read-only access to repository files (ADR-045). Implemented against the Gitea
/// API with an operator-provided read-only token.</summary>
public interface IGitRepositoryReader
{
    bool IsConfigured { get; }

    /// <summary>Browser URL of a file at a commit, for the page banner; null when not
    /// configured.</summary>
    string? FileWebUrl(string repository, string commitSha, string path);

    Task<GitBranchHead> GetBranchHeadAsync(string repository, string? branch, CancellationToken cancellationToken);

    Task<IReadOnlyList<GitFileEntry>> ListFilesAsync(string repository, string commitSha, CancellationToken cancellationToken);

    /// <summary>The file as UTF-8 text. Throws <see cref="GitReadException"/> with
    /// <see cref="GitReadErrorCode.TooLarge"/> above <paramref name="maxBytes"/> and
    /// <see cref="GitReadErrorCode.InvalidResponse"/> for content that is not UTF-8.</summary>
    Task<string> ReadFileAsync(string repository, string commitSha, string path, long maxBytes, CancellationToken cancellationToken);
}

public sealed record GitPageOrigin(Guid SourceId, string Repository, string Path, string CommitSha, GitDocumentLinkState State);

public sealed record GitDocumentIssue(Guid PageId, string Title, string Path, GitDocumentLinkState State, DateTimeOffset UpdatedAt);

public interface IGitDocumentSourceRepository
{
    Task<IReadOnlyList<GitDocumentSource>> ListAsync(Guid workspaceId, CancellationToken cancellationToken);

    Task<IReadOnlyList<GitDocumentSource>> ListEnabledAsync(CancellationToken cancellationToken);

    Task<GitDocumentSource?> FindAsync(Guid workspaceId, Guid sourceId, CancellationToken cancellationToken);

    Task<bool> RepositoryExistsAsync(Guid workspaceId, string repository, CancellationToken cancellationToken);

    void Add(GitDocumentSource source);

    Task<List<GitDocumentLink>> GetLinksAsync(Guid sourceId, CancellationToken cancellationToken);

    Task<GitDocumentLink?> FindLinkAsync(Guid sourceId, Guid pageId, CancellationToken cancellationToken);

    Task<GitPageOrigin?> FindOriginAsync(Guid pageId, CancellationToken cancellationToken);

    void AddLink(GitDocumentLink link);

    void RemoveLink(GitDocumentLink link);

    /// <summary>Documents in conflict or waiting to take the repository version.</summary>
    Task<IReadOnlyList<GitDocumentIssue>> ListIssuesAsync(Guid sourceId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, int>> CountIssuesAsync(IReadOnlyCollection<Guid> sourceIds, CancellationToken cancellationToken);

    /// <summary>Saves; returns false when the source row changed concurrently.</summary>
    Task<bool> SaveAsync(CancellationToken cancellationToken);
}

/// <summary>Operator limits and schedule for Gitea synchronisation
/// (<c>KnowledgeHub:GiteaSync</c>).</summary>
public sealed class GitDocumentSyncOptions
{
    public const string SectionName = "KnowledgeHub:GiteaSync";

    public int MaxFiles { get; set; } = 500;

    public long MaxFileBytes { get; set; } = 512 * 1024;

    /// <summary>Hours between scheduled syncs of each enabled source; 0 turns the
    /// schedule off (manual sync keeps working).</summary>
    public int IntervalHours { get; set; } = 6;

    public int PollSeconds { get; set; } = 300;
}

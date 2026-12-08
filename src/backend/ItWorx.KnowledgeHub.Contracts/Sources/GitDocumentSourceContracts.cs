namespace ItWorx.KnowledgeHub.Contracts.Sources;

/// <param name="Repository"><c>owner/name</c>.</param>
/// <param name="Branch">Empty follows the default branch.</param>
/// <param name="IncludePaths">Path globs; default <c>README.md</c> and <c>docs/**/*.md</c>.</param>
public sealed record CreateGitDocumentSourceRequest(string Repository, string? Branch, IReadOnlyList<string>? IncludePaths);

public sealed record ConfigureGitDocumentSourceRequest(string? Branch, IReadOnlyList<string>? IncludePaths, bool Enabled);

public sealed record GitSyncCountsResponse(int Created, int Updated, int Unchanged, int Conflicts, int Removed, int Skipped);

/// <param name="Path">Repository path of the file.</param>
/// <param name="Reason"><c>too_large</c>, <c>file_limit</c>, <c>not_found</c>,
/// <c>invalid_response</c> (for example not valid UTF-8) or <c>ambiguous_markers</c>.</param>
public sealed record GitSyncSkippedFileResponse(string Path, string Reason);

public sealed record GitDocumentSourceResponse(
    Guid Id,
    string Repository,
    string? Branch,
    IReadOnlyList<string> IncludePaths,
    bool Enabled,
    Guid? RootPageId,
    string LastStatus,
    string? LastErrorCode,
    DateTimeOffset? LastSyncedAt,
    string? LastCommitSha,
    string? LastBranch,
    GitSyncCountsResponse? LastCounts,
    int OpenIssues,
    string ETag,
    IReadOnlyList<GitSyncSkippedFileResponse> LastSkippedFiles);

/// <param name="Configured">False when the server has no Gitea URL and token.</param>
public sealed record GitDocumentSourceListResponse(bool Configured, int IntervalHours, IReadOnlyList<GitDocumentSourceResponse> Items);

public sealed record GitDocumentIssueResponse(Guid PageId, string Title, string Path, string State, DateTimeOffset UpdatedAt);

public sealed record GitDocumentIssueListResponse(IReadOnlyList<GitDocumentIssueResponse> Items);

public sealed record GitSyncQueuedResponse(Guid JobId, bool AlreadyQueued);

/// <param name="Resolution"><c>take-source</c> replaces the knowledge-base edits with
/// the repository version at the next sync; <c>detach</c> keeps the page as an ordinary
/// page that is no longer synchronised.</param>
public sealed record ResolveGitDocumentRequest(string Resolution);

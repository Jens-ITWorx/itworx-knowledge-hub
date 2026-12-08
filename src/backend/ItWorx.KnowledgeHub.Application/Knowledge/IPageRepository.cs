using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge;

public sealed record PageChildrenPage(IReadOnlyList<Page> Items, string? NextCursor);

/// <summary>One cursor-paginated page of the RAG publication manifest source rows
/// (docs/32-rag-publication-convention.md) — every page in the workspace carrying the
/// <c>rag:publish</c> tag (and, when a space filter is given, the matching
/// <c>rag:space:</c> tag too), regardless of trash/document-status, so the caller can
/// classify each one as live or retired.</summary>
public sealed record RagPublicationManifestPage(IReadOnlyList<Page> Items, string? NextCursor);

/// <summary>
/// Application-facing persistence port for pages. Concurrency is handled through
/// PostgreSQL's <c>xmin</c> system column as an opaque ETag string
/// (docs/08-database-schema.md — "byte/string concurrency token exposed as ETag"):
/// callers pass the ETag they last observed back into every mutating method, and the
/// implementation guarantees the write only applies if nothing has changed the row
/// since — never a lost update.
/// </summary>
public interface IPageRepository
{
    Task<Page?> FindAsync(Guid pageId, CancellationToken cancellationToken);

    /// <summary>The current opaque concurrency token for a page, for building the HTTP
    /// ETag on a read response.</summary>
    Task<string?> GetETagAsync(Guid pageId, CancellationToken cancellationToken);

    /// <summary>Loads a page for mutation and binds <paramref name="expectedETag"/> as
    /// the expected concurrency token. The subsequent <see cref="SaveChangesAsync"/>
    /// throws <see cref="ConcurrencyConflictException"/> if the row changed since that
    /// ETag was issued.</summary>
    Task<Page?> FindForUpdateAsync(Guid pageId, string expectedETag, CancellationToken cancellationToken);

    Task<PageChildrenPage> GetChildrenAsync(
        Guid workspaceId,
        Guid? parentPageId,
        bool includeTrashed,
        string? cursor,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>Every page in the workspace tagged <see cref="RagPublicationTags.Publish"/>
    /// (optionally narrowed to one <paramref name="spaceTag"/>), ordered by <c>Id</c>,
    /// cursor-paginated. Deliberately not scoped by trash state or
    /// <c>DocumentStatus</c> — a tagged page that has since been trashed or
    /// deprecated must still come back so the caller can report it as retired rather
    /// than silently disappearing from the manifest (docs/32-rag-publication-convention.md).
    /// </summary>
    Task<RagPublicationManifestPage> GetPublicationManifestAsync(
        Guid workspaceId,
        string? spaceTag,
        string? cursor,
        int limit,
        CancellationToken cancellationToken);

    Task<bool> HasChildrenAsync(Guid pageId, CancellationToken cancellationToken);

    /// <summary>Ancestor chain from the workspace root down to (and including) this
    /// page, for breadcrumbs.</summary>
    Task<IReadOnlyList<Page>> GetBreadcrumbAsync(Guid pageId, CancellationToken cancellationToken);

    /// <summary>All non-trashed pages in the workspace whose title matches
    /// <paramref name="normalizedTitle"/> case-insensitively — 0 results means
    /// unresolved, more than 1 means ambiguous (docs/11-markdown-and-linking.md).
    /// </summary>
    Task<IReadOnlyList<Page>> FindAllByNormalizedTitleAsync(
        Guid workspaceId,
        string normalizedTitle,
        CancellationToken cancellationToken);

    /// <summary>True when <paramref name="candidateId"/> is <paramref name="pageId"/>
    /// itself or a descendant of it — used to reject a move that would create a cycle.
    /// </summary>
    Task<bool> IsSameOrDescendantAsync(Guid pageId, Guid candidateId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Page>> GetSiblingsAsync(
        Guid workspaceId,
        Guid? parentPageId,
        bool includeTrashed,
        CancellationToken cancellationToken);

    /// <summary>The page's currently persisted links, as resolved at its last publish
    /// — this is the durable resolution record used for rendering, not a live
    /// re-resolution by text (docs/11-markdown-and-linking.md: a link must keep
    /// resolving to the same page even after that page's title changes).</summary>
    Task<IReadOnlyList<PageLink>> GetLinksForPageAsync(Guid sourcePageId, CancellationToken cancellationToken);

    /// <summary>Every non-trashed page whose most recently published content contains a
    /// *resolved* link to <paramref name="targetPageId"/> — "what links here"
    /// (docs/27-acceptance-matrix.md, M3-A03). Derived from the same durable
    /// <see cref="PageLink"/> rows <see cref="GetLinksForPageAsync"/> reads, so it stays
    /// correct across the target's own title/slug/tree changes.</summary>
    Task<IReadOnlyList<Page>> GetBacklinkSourcesAsync(Guid targetPageId, CancellationToken cancellationToken);

    /// <summary>All revisions of a page, most recent first — immutable history, never
    /// mutated (docs/07-domain-model.md).</summary>
    Task<IReadOnlyList<PageRevision>> GetRevisionsAsync(Guid pageId, CancellationToken cancellationToken);

    Task<PageRevision?> GetRevisionAsync(Guid pageId, long revisionNumber, CancellationToken cancellationToken);

    /// <summary>Permanently deletes every trashed page in the workspace whose retention
    /// window has elapsed, cascading its revisions, links and drafts — the explicit
    /// administrative purge (docs/09-data-safety: never a permanent delete through the
    /// normal UI flow). Returns the number of pages purged.</summary>
    Task<int> PurgeEligibleTrashedPagesAsync(Guid workspaceId, DateTimeOffset now, CancellationToken cancellationToken);

    void Add(Page page);

    void ReplaceLinks(Guid sourcePageId, IReadOnlyList<PageLink> links);

    void AddRevision(PageRevision revision);

    /// <summary>Commits all pending changes made through this repository since the last
    /// call. Throws <see cref="ConcurrencyConflictException"/> if any page loaded via
    /// <see cref="FindForUpdateAsync"/> changed underneath this unit of work.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed class ConcurrencyConflictException(Guid pageId) : Exception($"Page {pageId} was modified by another request.")
{
    public Guid PageId { get; } = pageId;
}

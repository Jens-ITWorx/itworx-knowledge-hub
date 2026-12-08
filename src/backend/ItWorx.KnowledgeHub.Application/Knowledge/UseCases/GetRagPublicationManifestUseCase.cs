using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record RagPublicationManifestQuery(Guid WorkspaceId, string? Space, string? Cursor, int Limit);

public enum RagPublicationManifestStatus
{
    Success,
    InvalidSpace
}

/// <summary><see cref="Markdown"/> and <see cref="Checksum"/> are always null when
/// <see cref="Retired"/> is true — a withdrawn or never-live publication carries only
/// identity, never its content (docs/32-rag-publication-convention.md).</summary>
public sealed record RagPublicationManifestEntry(
    Guid ContentId,
    string DocumentType,
    string DocumentStatus,
    string Title,
    string Slug,
    string CanonicalUrl,
    string? Markdown,
    long Revision,
    string? Checksum,
    string Locale,
    string? Space,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? PublishedAt,
    bool Retired,
    string? RetiredReason);

public sealed record RagPublicationManifestResult(
    RagPublicationManifestStatus Status,
    IReadOnlyList<RagPublicationManifestEntry> Items,
    string? NextCursor);

/// <summary>
/// A narrow, read-only view for RAGcore's n8n sync (docs/32-rag-publication-convention.md):
/// every page tagged <c>rag:publish</c>, classified as live (its content is included) or
/// retired (identity only, so the sync can safely withdraw it). There is no
/// <c>GET /pages</c> enumeration endpoint in this API — only <c>/pages/roots</c> plus a
/// tree walk — so this is the one reliable way an external consumer can discover the
/// full curated publication set without reconstructing the tree itself.
/// </summary>
public sealed class GetRagPublicationManifestUseCase(IPageRepository pages, RagPublicationOptions options)
{
    public async Task<RagPublicationManifestResult> ExecuteAsync(
        RagPublicationManifestQuery query, CancellationToken cancellationToken)
    {
        if (query.Space is not null && !RagPublicationTags.IsValidSpaceSlug(query.Space))
        {
            return new RagPublicationManifestResult(RagPublicationManifestStatus.InvalidSpace, [], null);
        }

        var spaceTag = query.Space is null ? null : RagPublicationTags.SpaceTagFor(query.Space);

        var page = await pages.GetPublicationManifestAsync(
            query.WorkspaceId, spaceTag, query.Cursor, query.Limit, cancellationToken);

        var items = page.Items.Select(ToItem).ToList();
        return new RagPublicationManifestResult(RagPublicationManifestStatus.Success, items, page.NextCursor);
    }

    private RagPublicationManifestEntry ToItem(Page source)
    {
        var (retired, retiredReason) = Classify(source);
        var canonicalUrl = $"{options.BaseUrl.TrimEnd('/')}/knowledge/{source.Id}/{source.SlugValue}";

        return new RagPublicationManifestEntry(
            source.Id,
            source.DocumentType.ToString(),
            source.DocumentStatus.ToString(),
            source.TitleValue,
            source.SlugValue,
            canonicalUrl,
            Markdown: retired ? null : source.Markdown,
            source.CurrentRevisionNumber,
            Checksum: retired ? null : source.ContentHash,
            RagPublicationTags.LocaleOf(source.Tags, options.PrimaryLocale),
            RagPublicationTags.SpaceOf(source.Tags),
            source.UpdatedAt,
            source.PublishedAt,
            retired,
            retiredReason);
    }

    /// <summary>Live means: not trashed, and either <see cref="DocumentStatus.Active"/>
    /// or <see cref="DocumentStatus.Deprecated"/> with the explicit
    /// <see cref="RagPublicationTags.AllowDeprecated"/> tag. Everything else that still
    /// carries <c>rag:publish</c> comes back retired, with a reason a sync consumer can
    /// log or act on (docs/32-rag-publication-convention.md).</summary>
    private static (bool Retired, string? Reason) Classify(Page page)
    {
        if (page.IsTrashed)
        {
            return (true, "trashed");
        }

        if (page.DocumentStatus == DocumentStatus.Active)
        {
            return (false, null);
        }

        if (page.DocumentStatus == DocumentStatus.Deprecated && RagPublicationTags.AllowsDeprecated(page.Tags))
        {
            return (false, null);
        }

        var reason = page.DocumentStatus switch
        {
            DocumentStatus.Draft => "draft",
            DocumentStatus.NeedsReview => "needs-review",
            DocumentStatus.Deprecated => "deprecated",
            DocumentStatus.Archived => "archived",
            _ => "status:" + page.DocumentStatus
        };

        return (true, reason);
    }
}

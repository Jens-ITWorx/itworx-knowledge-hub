using System.Globalization;

namespace ItWorx.KnowledgeHub.Domain.Knowledge;

/// <summary>
/// The curated publication convention that decides which wiki content is offered to
/// RAGcore. It is expressed entirely in the page's existing <see cref="Page.Tags"/> —
/// no new column, no second editorial model, nothing an author has to learn beyond a
/// tag (docs/32-rag-publication-convention.md).
/// </summary>
/// <remarks>
/// Tags are matched <b>exactly</b>, lowercase. The persisted <c>tags</c> column is a
/// PostgreSQL <c>text[]</c> and the selection filter runs as an array-containment
/// predicate in SQL, which is case-sensitive; a page tagged <c>RAG:Publish</c> is
/// therefore not selected. This is deliberate: a silent case-insensitive fallback in
/// C# would disagree with the SQL filter and make selection depend on where the check
/// happened.
/// </remarks>
public static class RagPublicationTags
{
    /// <summary>Opt-in marker. Without it a page is never offered to RAGcore, however
    /// published or active it is.</summary>
    public const string Publish = "rag:publish";

    /// <summary>Prefix for the target knowledge space, e.g. <c>rag:space:fleet-ops</c>.
    /// A page without one belongs to no space and is only returned by an unfiltered
    /// manifest request.</summary>
    public const string SpacePrefix = "rag:space:";

    /// <summary>Prefix for the content locale, e.g. <c>locale:nl-BE</c>. Absent means
    /// "the Knowledge Hub's primary locale" — never "English".</summary>
    public const string LocalePrefix = "locale:";

    /// <summary>Explicit permission to keep syncing a page after it has been marked
    /// <see cref="DocumentStatus.Deprecated"/>. Without it, deprecation retires the
    /// document downstream.</summary>
    public const string AllowDeprecated = "rag:allow-deprecated";

    public static bool IsSelected(IReadOnlyList<string> tags) => tags.Contains(Publish, StringComparer.Ordinal);

    public static bool AllowsDeprecated(IReadOnlyList<string> tags) =>
        tags.Contains(AllowDeprecated, StringComparer.Ordinal);

    /// <summary>The single space tag on a page, or null. When a page carries more than
    /// one, the alphabetically first is used and the caller is expected to treat the
    /// duplicate as an editorial mistake rather than fan the page out to every space.
    /// </summary>
    public static string? SpaceOf(IReadOnlyList<string> tags) => FirstSuffix(tags, SpacePrefix);

    /// <summary>The declared locale, or null when the page does not declare one.</summary>
    public static string? DeclaredLocaleOf(IReadOnlyList<string> tags) => FirstSuffix(tags, LocalePrefix);

    /// <summary>The locale to publish under: the page's own declared locale, falling
    /// back to the Knowledge Hub's configured primary locale. Never defaults to
    /// English.</summary>
    public static string LocaleOf(IReadOnlyList<string> tags, string primaryLocale) =>
        DeclaredLocaleOf(tags) ?? primaryLocale;

    /// <summary>The space tag matching a requested space slug, for the SQL filter.</summary>
    public static string SpaceTagFor(string space) =>
        SpacePrefix + space.ToLowerInvariant();

    private static string? FirstSuffix(IReadOnlyList<string> tags, string prefix)
    {
        string? best = null;
        foreach (var tag in tags)
        {
            if (!tag.StartsWith(prefix, StringComparison.Ordinal) || tag.Length == prefix.Length)
            {
                continue;
            }

            var value = tag[prefix.Length..];
            if (best is null || string.Compare(value, best, StringComparison.Ordinal) < 0)
            {
                best = value;
            }
        }

        return best;
    }

    /// <summary>Slug shape accepted for a space filter: the same conservative shape the
    /// tag itself uses, so a query parameter can never smuggle an array literal or a
    /// wildcard into the containment predicate.</summary>
    public static bool IsValidSpaceSlug(string? space) =>
        space is not null
        && space.Length is > 0 and <= 64
        && space.All(character =>
            char.IsAsciiLetterOrDigit(character) && !char.IsUpper(character)
            || character is '-' or '_' or '.');

    public static string Normalize(string value) => value.Trim().ToLower(CultureInfo.InvariantCulture);
}

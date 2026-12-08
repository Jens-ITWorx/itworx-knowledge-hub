namespace ItWorx.KnowledgeHub.Application.Knowledge;

public sealed record ResolvedLinkTarget(Guid PageId, string Slug);

/// <summary>
/// Renders sanitized, safe HTML from Markdown source. HTML is derived and disposable
/// (docs/11-markdown-and-linking.md); the Markdown itself remains the canonical,
/// human-readable, stored form. Implementations must sanitize against an allowlist —
/// raw HTML, script content and unsafe URL schemes must never reach the response
/// (docs/12-auth-security.md, docs/26-threat-model.md).
/// </summary>
public interface IMarkdownRenderer
{
    /// <param name="markdown">Raw authored Markdown, including <c>[[..]]</c> internal
    /// links.</param>
    /// <param name="resolvedLinks">Normalized target title (see
    /// <see cref="InternalLinkExtractor.NormalizeTitle"/>) to the page it resolves to.
    /// A target absent from this dictionary renders as an unresolved-link marker
    /// rather than a broken anchor.</param>
    string RenderToSafeHtml(string markdown, IReadOnlyDictionary<string, ResolvedLinkTarget> resolvedLinks);
}

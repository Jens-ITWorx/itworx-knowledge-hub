using System.Text.RegularExpressions;
using Ganss.Xss;
using ItWorx.KnowledgeHub.Application.Knowledge;
using Markdig;

namespace ItWorx.KnowledgeHub.Infrastructure.Knowledge;

/// <summary>
/// Renders sanitized, safe HTML from authored Markdown (docs/11-markdown-and-linking.md,
/// "Rendering safety"). Two independent layers, deliberately not relied on alone:
/// <list type="number">
/// <item>Markdig with raw HTML disabled — malformed or malicious literal
/// <c>&lt;tag&gt;</c> content in the Markdown source is escaped as text, never passed
/// through as HTML.</item>
/// <item>An allowlist HTML sanitizer over Markdig's *output* — catches anything a
/// future Markdig extension might emit that we did not anticipate, rewrites external
/// links with a safe <c>rel</c>, and blocks <c>javascript:</c>/<c>data:</c> URLs.</item>
/// </list>
/// </summary>
public sealed partial class MarkdownRenderer : IMarkdownRenderer
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .DisableHtml()
        .Build();

    private readonly HtmlSanitizer _sanitizer = BuildSanitizer();

    public string RenderToSafeHtml(string markdown, IReadOnlyDictionary<string, ResolvedLinkTarget> resolvedLinks)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        ArgumentNullException.ThrowIfNull(resolvedLinks);

        // Stored import markers are intentionally preserved in Page.Markdown for
        // idempotent source refreshes and byte-exact user-note protection. Strip only
        // the four known tokens from this transient render input.
        var renderInput = ManagedMarkdownControlMarkers.RemoveFromRenderInput(markdown);
        var withResolvedLinks = SubstituteResolvedInternalLinks(renderInput, resolvedLinks);
        var html = Markdig.Markdown.ToHtml(withResolvedLinks, Pipeline);
        return _sanitizer.Sanitize(html);
    }

    /// <summary>
    /// Rewrites only the internal links that resolved to a real page into standard
    /// CommonMark link syntax (<c>[Label](url)</c>) so Markdig renders a normal,
    /// already-escaped anchor. Ambiguous/unresolved targets are left as literal
    /// <c>[[..]]</c> text — visible to the author as plainly not a working link,
    /// without needing raw HTML (which is disabled) to mark them specially.
    /// </summary>
    private static string SubstituteResolvedInternalLinks(
        string markdown,
        IReadOnlyDictionary<string, ResolvedLinkTarget> resolvedLinks)
    {
        return WikiLinkPattern().Replace(markdown, match =>
        {
            var body = match.Groups["body"].Value;
            var separatorIndex = body.IndexOf('|', StringComparison.Ordinal);
            var targetText = (separatorIndex < 0 ? body : body[..separatorIndex]).Trim();
            var label = separatorIndex < 0 ? targetText : body[(separatorIndex + 1)..].Trim();

            if (targetText.Length == 0)
            {
                return match.Value;
            }

            var normalized = InternalLinkExtractor.NormalizeTitle(targetText);
            if (!resolvedLinks.TryGetValue(normalized, out var target))
            {
                return match.Value;
            }

            var safeLabel = label.Replace("[", "\\[", StringComparison.Ordinal).Replace("]", "\\]", StringComparison.Ordinal);
            return $"[{safeLabel}](/knowledge/{target.PageId}/{target.Slug})";
        });
    }

    private static HtmlSanitizer BuildSanitizer()
    {
        var sanitizer = new HtmlSanitizer();

        // Mermaid fenced code blocks render as syntax-highlighted source
        // (docs/11-markdown-and-linking.md — "Mermaid fenced blocks are rendered in
        // strict mode"; the diagram itself is drawn client-side from this safely
        // escaped <pre><code> source, never from server-trusted markup).
        sanitizer.AllowedTags.Add("pre");
        sanitizer.AllowedTags.Add("code");
        sanitizer.AllowedTags.Add("del");
        sanitizer.AllowedTags.Add("input"); // task-list checkboxes only (see AllowedAttributes/PostProcessNode)
        sanitizer.AllowedAttributes.Add("class");
        sanitizer.AllowedAttributes.Add("id");
        sanitizer.AllowedAttributes.Add("type");
        sanitizer.AllowedAttributes.Add("checked");
        sanitizer.AllowedAttributes.Add("disabled");
        sanitizer.AllowedCssProperties.Clear();
        sanitizer.AllowedSchemes.Clear();
        sanitizer.AllowedSchemes.Add("http");
        sanitizer.AllowedSchemes.Add("https");
        sanitizer.AllowedSchemes.Add("mailto");

        sanitizer.PostProcessNode += (_, args) =>
        {
            if (args.Node is not AngleSharp.Dom.IElement element)
            {
                return;
            }

            if (string.Equals(element.TagName, "input", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(element.GetAttribute("type"), "checkbox", StringComparison.OrdinalIgnoreCase))
            {
                element.Remove();
                return;
            }

            if (string.Equals(element.TagName, "a", StringComparison.OrdinalIgnoreCase))
            {
                var href = element.GetAttribute("href") ?? string.Empty;
                if (href.StartsWith('/'))
                {
                    // Internal wiki link — no rel hardening needed for a same-origin path.
                    return;
                }

                element.SetAttribute("rel", "noopener noreferrer nofollow");
                element.SetAttribute("target", "_blank");
            }
        };

        return sanitizer;
    }

    [GeneratedRegex(@"\[\[(?<body>[^\[\]]+)\]\]", RegexOptions.Compiled)]
    private static partial Regex WikiLinkPattern();
}

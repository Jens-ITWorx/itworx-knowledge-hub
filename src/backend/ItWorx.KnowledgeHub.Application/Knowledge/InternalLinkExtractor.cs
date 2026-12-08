using System.Text.RegularExpressions;

namespace ItWorx.KnowledgeHub.Application.Knowledge;

public sealed record ExtractedLink(int OccurrenceIndex, string TargetText, string? DisplayLabel);

/// <summary>
/// Extracts <c>[[Target title]]</c> / <c>[[Target title|Label]]</c> internal-link
/// authoring syntax from Markdown source (docs/11-markdown-and-linking.md). Pure text
/// analysis — resolving each target to a stable page ID is a separate, database-aware
/// step performed by the use case that calls this.
/// </summary>
public static partial class InternalLinkExtractor
{
    public static IReadOnlyList<ExtractedLink> Extract(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);

        var results = new List<ExtractedLink>();
        var occurrence = 0;

        foreach (Match match in Pattern().Matches(markdown))
        {
            var body = match.Groups["body"].Value;
            var separatorIndex = body.IndexOf('|', StringComparison.Ordinal);

            var targetText = (separatorIndex < 0 ? body : body[..separatorIndex]).Trim();
            var label = separatorIndex < 0 ? null : body[(separatorIndex + 1)..].Trim();

            if (targetText.Length == 0)
            {
                continue;
            }

            results.Add(new ExtractedLink(occurrence, targetText, string.IsNullOrEmpty(label) ? null : label));
            occurrence++;
        }

        return results;
    }

    public static string NormalizeTitle(string title) => title.Trim().ToLowerInvariant();

    [GeneratedRegex(@"\[\[(?<body>[^\[\]]+)\]\]", RegexOptions.Compiled)]
    private static partial Regex Pattern();
}

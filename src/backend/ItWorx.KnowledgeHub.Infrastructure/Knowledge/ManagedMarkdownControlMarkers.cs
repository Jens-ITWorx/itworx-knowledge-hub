using System.Text.RegularExpressions;

namespace ItWorx.KnowledgeHub.Infrastructure.Knowledge;

/// <summary>
/// Import control markers are part of the canonical stored Markdown and must remain
/// available to safe, region-aware synchronisation. They are implementation metadata,
/// however, and must not leak into the reader-facing rendering.
/// </summary>
internal static partial class ManagedMarkdownControlMarkers
{
    internal const string ManagedSourceStart = "<!-- managed-source:start -->";
    internal const string ManagedSourceEnd = "<!-- managed-source:end -->";
    internal const string UserNotesStart = "<!-- user-notes:start -->";
    internal const string UserNotesEnd = "<!-- user-notes:end -->";

    private static readonly string[] KnownMarkers =
    [
        ManagedSourceStart,
        ManagedSourceEnd,
        UserNotesStart,
        UserNotesEnd
    ];

    /// <summary>
    /// Removes only the four exact, known control tokens from a transient rendering
    /// copy. Replacing each token with a line break also prevents an inline end marker
    /// from joining source text and user notes. Unknown comments/HTML remain present
    /// and are rendered as inert escaped text by the normal Markdown security pipeline.
    /// </summary>
    internal static string RemoveFromRenderInput(string markdown)
    {
        var renderInput = markdown.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');

        foreach (var marker in KnownMarkers)
        {
            renderInput = renderInput.Replace(marker, "\n", StringComparison.Ordinal);
        }

        // Marker-only lines can leave harmless but noisy runs of blank lines. This is
        // render-only normalization: the canonical stored bytes are never rewritten.
        return ExcessBlankLines().Replace(renderInput, "\n\n");
    }

    [GeneratedRegex(@"\n[\t ]*\n(?:[\t ]*\n)+", RegexOptions.CultureInvariant)]
    private static partial Regex ExcessBlankLines();
}

using System.Security.Cryptography;
using System.Text;

namespace ItWorx.KnowledgeHub.Domain.Knowledge;

/// <summary>
/// A page whose content partly comes from an outside source (ADR-045). The stored
/// Markdown holds exactly one managed region, which only synchronisation replaces, and
/// exactly one user-notes region, which synchronisation never touches. Same markers as
/// the server-folder intake tool (<c>tools/knowledge-ingestion/managed-markdown.mjs</c>).
/// </summary>
public static class ManagedMarkdown
{
    public const string ManagedStart = "<!-- managed-source:start -->";
    public const string ManagedEnd = "<!-- managed-source:end -->";
    public const string NotesStart = "<!-- user-notes:start -->";
    public const string NotesEnd = "<!-- user-notes:end -->";

    /// <summary>A new managed document with empty user notes.</summary>
    public static string Create(string sourceMarkdown) =>
        $"{ManagedStart}\n{Normalize(sourceMarkdown)}{ManagedEnd}\n\n{NotesStart}\n\n{NotesEnd}\n";

    /// <summary>The managed region's content, or <see langword="null"/> when the document
    /// does not have exactly one valid managed and one user-notes region.</summary>
    public static string? GetManagedContent(string markdown)
    {
        if (!TryGetRegions(markdown, out var managedStart, out var managedEnd, out _, out _))
        {
            return null;
        }

        var contentStart = managedStart + ManagedStart.Length;
        return markdown[contentStart..managedEnd].TrimStart('\n');
    }

    /// <summary>Replaces only the managed region. Returns <see langword="null"/> when the
    /// regions are not valid, so a caller can refuse instead of guessing.</summary>
    public static string? ReplaceManaged(string current, string sourceMarkdown)
    {
        if (!TryGetRegions(current, out var managedStart, out var managedEnd, out _, out _))
        {
            return null;
        }

        var replacement = $"{ManagedStart}\n{Normalize(sourceMarkdown)}{ManagedEnd}";
        return string.Concat(current.AsSpan(0, managedStart), replacement, current.AsSpan(managedEnd + ManagedEnd.Length));
    }

    /// <summary>SHA-256 of the managed region as stored; detects edits made outside the
    /// synchronisation. Null for a document without valid regions.</summary>
    public static string? HashManaged(string markdown) =>
        GetManagedContent(markdown) is { } content
            ? Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)))
            : null;

    public static string Normalize(string value) =>
        value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').TrimEnd() + "\n";

    private static readonly string[] Markers = [ManagedStart, ManagedEnd, NotesStart, NotesEnd];

    /// <summary>
    /// Finds the four regions. First the strict rule (each marker occurs exactly once
    /// anywhere), which every existing page satisfies and whose result is unchanged. Only
    /// when that fails, for a source that itself mentions the markers (for example the
    /// documentation of this format), a marker counts solely as an entire line outside a
    /// fenced code block, and each must then occur exactly once, in order. Anything else
    /// stays invalid, so callers keep refusing instead of guessing (ADR-045 rule 5).
    /// </summary>
    private static bool TryGetRegions(string markdown, out int managedStart, out int managedEnd, out int notesStart, out int notesEnd) =>
        TryGetUniqueRegions(markdown, out managedStart, out managedEnd, out notesStart, out notesEnd)
        || TryGetLineRegions(markdown, out managedStart, out managedEnd, out notesStart, out notesEnd);

    private static bool TryGetUniqueRegions(string markdown, out int managedStart, out int managedEnd, out int notesStart, out int notesEnd)
    {
        managedStart = markdown.IndexOf(ManagedStart, StringComparison.Ordinal);
        managedEnd = managedStart < 0 ? -1 : markdown.IndexOf(ManagedEnd, managedStart + ManagedStart.Length, StringComparison.Ordinal);
        notesStart = managedEnd < 0 ? -1 : markdown.IndexOf(NotesStart, managedEnd + ManagedEnd.Length, StringComparison.Ordinal);
        notesEnd = notesStart < 0 ? -1 : markdown.IndexOf(NotesEnd, notesStart + NotesStart.Length, StringComparison.Ordinal);
        if (managedStart < 0 || managedEnd < 0 || notesStart < 0 || notesEnd < 0)
        {
            return false;
        }

        foreach (var marker in Markers)
        {
            if (markdown.IndexOf(marker, StringComparison.Ordinal) != markdown.LastIndexOf(marker, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryGetLineRegions(string markdown, out int managedStart, out int managedEnd, out int notesStart, out int notesEnd)
    {
        managedStart = managedEnd = notesStart = notesEnd = -1;
        Span<int> found = [-1, -1, -1, -1];
        var fenceChar = '\0';
        var fenceLength = 0;
        var position = 0;
        while (true)
        {
            var newline = markdown.IndexOf('\n', position);
            var lineEnd = newline < 0 ? markdown.Length : newline;
            var line = markdown.AsSpan(position, lineEnd - position).TrimEnd('\r');
            if (fenceChar != '\0')
            {
                if (TryReadFence(line, out var character, out var length, out var rest)
                    && character == fenceChar && length >= fenceLength && rest.IsWhiteSpace())
                {
                    fenceChar = '\0';
                }
            }
            else if (TryReadFence(line, out var character, out var length, out var rest)
                     && !(character == '`' && rest.Contains('`')))
            {
                fenceChar = character;
                fenceLength = length;
            }
            else
            {
                for (var i = 0; i < Markers.Length; i++)
                {
                    if (line.SequenceEqual(Markers[i]))
                    {
                        if (found[i] >= 0)
                        {
                            return false;
                        }

                        found[i] = position;
                    }
                }
            }

            if (newline < 0)
            {
                break;
            }

            position = newline + 1;
        }

        if (found[0] < 0 || !(found[0] < found[1] && found[1] < found[2] && found[2] < found[3]))
        {
            return false;
        }

        (managedStart, managedEnd, notesStart, notesEnd) = (found[0], found[1], found[2], found[3]);
        return true;
    }

    /// <summary>A CommonMark code fence: at most three spaces of indentation, then at least
    /// three backticks or tildes.</summary>
    private static bool TryReadFence(ReadOnlySpan<char> line, out char character, out int length, out ReadOnlySpan<char> rest)
    {
        character = '\0';
        length = 0;
        rest = default;
        var indent = 0;
        while (indent < line.Length && indent < 4 && line[indent] == ' ')
        {
            indent++;
        }

        if (indent > 3 || indent >= line.Length || (line[indent] != '`' && line[indent] != '~'))
        {
            return false;
        }

        character = line[indent];
        var end = indent;
        while (end < line.Length && line[end] == character)
        {
            end++;
        }

        length = end - indent;
        rest = line[end..];
        return length >= 3;
    }
}

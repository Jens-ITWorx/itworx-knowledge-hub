using System.Text;

namespace ItWorx.KnowledgeHub.Domain.Attachments;

/// <summary>
/// A display filename that has been validated to be free of path separators, control
/// characters and directory-traversal segments (docs/13-attachments.md — "sanitize
/// display filename; reject path separators/control characters"). Never used to derive
/// a physical storage path — that is always the blob's content hash.
/// </summary>
public sealed class SafeFilename
{
    public const int MaximumLength = 255;

    private SafeFilename(string value) => Value = value;

    public string Value { get; }

    public static SafeFilename Create(string rawFilename)
    {
        if (string.IsNullOrWhiteSpace(rawFilename))
        {
            throw new ArgumentException("Filename cannot be empty.", nameof(rawFilename));
        }

        // Strip any directory component a browser or client might send — only the
        // leaf name is ever a legitimate display filename.
        var leaf = rawFilename.Replace('\\', '/').Split('/')[^1];

        if (leaf.Length == 0 || leaf is "." or "..")
        {
            throw new ArgumentException("Filename resolves to no safe leaf name.", nameof(rawFilename));
        }

        foreach (var rune in leaf.EnumerateRunes())
        {
            if (Rune.IsControl(rune))
            {
                throw new ArgumentException("Filename contains a control character.", nameof(rawFilename));
            }
        }

        if (leaf.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("Filename contains a null byte.", nameof(rawFilename));
        }

        var trimmed = leaf.Trim();
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("Filename is blank after trimming.", nameof(rawFilename));
        }

        if (trimmed.Length > MaximumLength)
        {
            trimmed = trimmed[..MaximumLength];
        }

        return new SafeFilename(trimmed);
    }

    /// <summary>All lowercase extensions present, e.g. <c>"report.tar.gz"</c> →
    /// <c>[".tar", ".gz"]</c> — used to detect a double-extension trick
    /// (docs/13-attachments.md security tests: "double extensions").</summary>
    public IReadOnlyList<string> AllExtensions()
    {
        var segments = Value.Split('.');
        if (segments.Length <= 1)
        {
            return [];
        }

        return segments[1..].Select(segment => "." + segment.ToLowerInvariant()).ToList();
    }

    public string? LastExtension() => AllExtensions() is { Count: > 0 } extensions ? extensions[^1] : null;
}

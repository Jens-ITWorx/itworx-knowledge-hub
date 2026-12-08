namespace ItWorx.KnowledgeHub.Application.Common;

/// <summary>
/// Shared "is this URL safe to store and later render as a link" check
/// (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md, audit finding H2). Only
/// `http`/`https` are accepted by default — no `javascript:`, `data:`, `file:` or any
/// other scheme, regardless of how a client encodes it, and the value is never
/// silently rewritten (no normalization that could change its meaning): a caller
/// either gets back exactly the trimmed input it sent, or an explicit validation
/// failure it can react to.
/// </summary>
public static class SafeUrlValidator
{
    private static readonly string[] DefaultAllowedSchemes = ["http", "https"];

    /// <summary>Returns <c>null</c> when <paramref name="value"/> is empty (an
    /// optional URL field left blank is always valid) or a well-formed absolute URL
    /// using an allowed scheme; otherwise a single human-readable Dutch validation
    /// message naming <paramref name="fieldLabel"/>.</summary>
    public static string? Validate(string? value, string fieldLabel, int maxLength, IReadOnlyCollection<string>? allowedSchemes = null)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            return $"{fieldLabel} mag maximaal {maxLength} tekens bevatten.";
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return $"{fieldLabel} moet een geldige, absolute URL zijn.";
        }

        var schemes = allowedSchemes ?? DefaultAllowedSchemes;
        if (!schemes.Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase))
        {
            return $"{fieldLabel} moet beginnen met {string.Join(" of ", schemes)}.";
        }

        return null;
    }
}

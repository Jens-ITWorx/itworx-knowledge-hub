using System.Globalization;
using System.Text;

namespace ItWorx.KnowledgeHub.Domain.Knowledge;

/// <summary>
/// A human-readable, URL-safe identifier derived from a page title. Never the
/// authoritative identity of a page — <see cref="PageId"/> is (docs/11-markdown-and-linking.md,
/// "stable page ID prevents identity loss").
/// </summary>
public sealed record PageSlug
{
    public const int MaximumLength = 320;

    private PageSlug(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static PageSlug FromTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);

        var decomposed = title.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var previousWasSeparator = false;

        foreach (var rune in decomposed.EnumerateRunes())
        {
            if (CharUnicodeInfo.GetUnicodeCategory(rune.Value) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (Rune.IsLetterOrDigit(rune))
            {
                builder.Append(Rune.ToLowerInvariant(rune));
                previousWasSeparator = false;
            }
            else if (!previousWasSeparator && builder.Length > 0)
            {
                builder.Append('-');
                previousWasSeparator = true;
            }
        }

        while (builder.Length > 0 && builder[^1] == '-')
        {
            builder.Length--;
        }

        var slug = builder.ToString();
        if (slug.Length > MaximumLength)
        {
            slug = slug[..MaximumLength].TrimEnd('-');
        }

        return new PageSlug(slug.Length == 0 ? "pagina" : slug);
    }

    public override string ToString() => Value;
}

using System.Globalization;
using System.Text;

namespace ItWorx.KnowledgeHub.Domain.Identity;

public sealed record WorkspaceName
{
    public const int MaximumLength = 200;

    private WorkspaceName(string value, string slug)
    {
        Value = value;
        Slug = slug;
    }

    public string Value { get; }

    /// <summary>Normalized, URL-safe, lowercase identity derived from the name.</summary>
    public string Slug { get; }

    public static WorkspaceName Create(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        var normalized = value.Trim();
        if (normalized.Length == 0)
        {
            throw new ArgumentException("A workspace name cannot be empty.", nameof(value));
        }

        if (normalized.Length > MaximumLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                $"A workspace name cannot exceed {MaximumLength} characters.");
        }

        return new WorkspaceName(normalized, Slugify(normalized));
    }

    private static string Slugify(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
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
        return slug.Length == 0 ? "workspace" : slug;
    }

    public override string ToString() => Value;
}

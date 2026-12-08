using System.Text.RegularExpressions;

namespace ItWorx.KnowledgeHub.Domain.Identity;

/// <summary>
/// A normalized email address used as a login identifier. This is intentionally a light
/// shape check, not full RFC 5322 validation: the authoritative rule is "did the operator
/// who created this account intend it to be reachable", not maximal spec conformance.
/// </summary>
public sealed partial record EmailAddress
{
    public const int MaximumLength = 320;

    private EmailAddress(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static EmailAddress Create(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        var normalized = value.Trim().ToLowerInvariant();
        if (normalized.Length == 0)
        {
            throw new ArgumentException("An email address cannot be empty.", nameof(value));
        }

        if (normalized.Length > MaximumLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                $"An email address cannot exceed {MaximumLength} characters.");
        }

        if (!ShapePattern().IsMatch(normalized))
        {
            throw new ArgumentException("The value is not a valid email address.", nameof(value));
        }

        return new EmailAddress(normalized);
    }

    public static bool TryCreate(string value, out EmailAddress? emailAddress)
    {
        try
        {
            emailAddress = Create(value);
            return true;
        }
        catch (ArgumentException)
        {
            emailAddress = null;
            return false;
        }
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled)]
    private static partial Regex ShapePattern();

    public override string ToString() => Value;
}

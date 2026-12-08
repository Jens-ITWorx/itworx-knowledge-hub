using System.Globalization;

namespace ItWorx.KnowledgeHub.Domain.Knowledge;

/// <summary>
/// A lexicographically sortable key controlling sibling order under one parent.
/// Fixed-width zero-padded decimal strings keep simple, predictable comparisons and
/// leave room to insert between two existing keys without renumbering the whole
/// sibling set (docs/03-information-architecture.md — "stable fractional/order keys
/// per sibling set").
/// </summary>
public sealed record SortKey
{
    private const int Width = 12;
    private const long Step = 1000;

    private SortKey(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static SortKey First() => FromLong(Step);

    public static SortKey Next(SortKey previous) => FromLong(ToLong(previous) + Step);

    /// <summary>A key strictly between <paramref name="lower"/> and
    /// <paramref name="upper"/>, for inserting between two existing siblings.</summary>
    public static SortKey Between(SortKey? lower, SortKey? upper)
    {
        var lowerValue = lower is null ? 0 : ToLong(lower);
        var upperValue = upper is null ? lowerValue + (Step * 2) : ToLong(upper);

        if (upperValue - lowerValue < 2)
        {
            // Out of precision to bisect further; caller should renumber siblings.
            // Extremely unlikely in practice given the wide starting step.
            throw new InvalidOperationException(
                "No room remains between these two sort keys; renumber the sibling set.");
        }

        return FromLong(lowerValue + ((upperValue - lowerValue) / 2));
    }

    public static SortKey Parse(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length != Width || !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            throw new ArgumentException($"'{value}' is not a valid sort key.", nameof(value));
        }

        return new SortKey(value);
    }

    private static SortKey FromLong(long value) =>
        new(value.ToString(CultureInfo.InvariantCulture).PadLeft(Width, '0'));

    private static long ToLong(SortKey key) => long.Parse(key.Value, CultureInfo.InvariantCulture);

    public override string ToString() => Value;
}

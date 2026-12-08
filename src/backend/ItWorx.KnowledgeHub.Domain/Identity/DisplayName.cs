namespace ItWorx.KnowledgeHub.Domain.Identity;

public sealed record DisplayName
{
    public const int MaximumLength = 200;

    private DisplayName(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static DisplayName Create(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        var normalized = value.Trim();
        if (normalized.Length == 0)
        {
            throw new ArgumentException("A display name cannot be empty.", nameof(value));
        }

        if (normalized.Length > MaximumLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                $"A display name cannot exceed {MaximumLength} characters.");
        }

        return new DisplayName(normalized);
    }

    public override string ToString() => Value;
}

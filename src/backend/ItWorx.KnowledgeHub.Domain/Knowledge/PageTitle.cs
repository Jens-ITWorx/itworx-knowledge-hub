namespace ItWorx.KnowledgeHub.Domain.Knowledge;

public sealed record PageTitle
{
    public const int MaximumLength = 300;

    private PageTitle(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static PageTitle Create(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        var normalized = value.Trim();
        if (normalized.Length == 0)
        {
            throw new ArgumentException("A page title cannot be empty.", nameof(value));
        }

        if (normalized.Length > MaximumLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                $"A page title cannot exceed {MaximumLength} characters.");
        }

        return new PageTitle(normalized);
    }

    public override string ToString() => Value;
}

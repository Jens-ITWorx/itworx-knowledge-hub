namespace ItWorx.KnowledgeHub.Domain.Knowledge;

public readonly record struct PageId(Guid Value)
{
    public static PageId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}

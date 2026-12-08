namespace ItWorx.KnowledgeHub.Domain.Migration;

public enum ImportItemStatus
{
    Planned = 0,
    Imported = 1,
    Skipped = 2,
    Failed = 3,
    Conflict = 4
}

namespace ItWorx.KnowledgeHub.Domain.Migration;

public enum ImportSourceKind
{
    Markdown = 0,
    SqliteRow = 1,
    Asset = 2,
    Unsupported = 3
}

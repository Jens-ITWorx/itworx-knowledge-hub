namespace ItWorx.KnowledgeHub.Domain.Migration;

/// <summary>
/// Links one imported target row to the job/item that created it
/// (docs/08-database-schema.md — "import_provenance... the authoritative rollback
/// scope"). Rollback deletes exactly the target rows named here, and only when the
/// target has not since been edited by a user (docs/17-leafwiki-migration.md —
/// "preserve any subsequent user-edited target... rather than deleting it").
/// </summary>
public sealed class ImportProvenance
{
    private ImportProvenance(
        Guid id,
        Guid importJobId,
        Guid importItemId,
        ImportTargetEntityType targetEntityType,
        Guid targetEntityId,
        DateTimeOffset createdAt)
    {
        Id = id;
        ImportJobId = importJobId;
        ImportItemId = importItemId;
        TargetEntityType = targetEntityType;
        TargetEntityId = targetEntityId;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid ImportJobId { get; private set; }

    public Guid ImportItemId { get; private set; }

    public ImportTargetEntityType TargetEntityType { get; private set; }

    public Guid TargetEntityId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static ImportProvenance Create(
        Guid importJobId, Guid importItemId, ImportTargetEntityType targetEntityType, Guid targetEntityId, DateTimeOffset now) =>
        new(Guid.NewGuid(), importJobId, importItemId, targetEntityType, targetEntityId, now);
}

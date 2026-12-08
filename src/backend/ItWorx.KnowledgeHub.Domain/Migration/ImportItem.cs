namespace ItWorx.KnowledgeHub.Domain.Migration;

/// <summary>
/// One discovered source item and its target mapping (docs/08-database-schema.md —
/// "import_items", unique per <c>(import_job_id, source_identity)</c>).
/// <see cref="SourceIdentity"/> is a stable identifier within the source (a relative
/// path, or a table-qualified row key) used both for idempotent re-import detection
/// and as rollback/provenance evidence.
/// </summary>
public sealed class ImportItem
{
    private ImportItem(
        Guid id,
        Guid importJobId,
        string sourceIdentity,
        ImportSourceKind sourceKind,
        string sourceSha256,
        ImportItemStatus status,
        string? diagnostic,
        Guid? targetPageId)
    {
        Id = id;
        ImportJobId = importJobId;
        SourceIdentity = sourceIdentity;
        SourceKind = sourceKind;
        SourceSha256 = sourceSha256;
        Status = status;
        Diagnostic = diagnostic;
        TargetPageId = targetPageId;
    }

    public Guid Id { get; private set; }

    public Guid ImportJobId { get; private set; }

    public string SourceIdentity { get; private set; }

    public ImportSourceKind SourceKind { get; private set; }

    public string SourceSha256 { get; private set; }

    public ImportItemStatus Status { get; private set; }

    public string? Diagnostic { get; private set; }

    /// <summary>Set once the item's target page exists — lets a second run of the same
    /// plan recognize "already imported" without re-scanning provenance.</summary>
    public Guid? TargetPageId { get; private set; }

    public static ImportItem Planned(
        Guid importJobId, string sourceIdentity, ImportSourceKind sourceKind, string sourceSha256) =>
        new(Guid.NewGuid(), importJobId, sourceIdentity, sourceKind, sourceSha256, ImportItemStatus.Planned, null, null);

    public void MarkImported(Guid targetPageId)
    {
        Status = ImportItemStatus.Imported;
        TargetPageId = targetPageId;
        Diagnostic = null;
    }

    public void MarkSkipped(string reason)
    {
        Status = ImportItemStatus.Skipped;
        Diagnostic = reason;
    }

    public void MarkConflict(string reason)
    {
        Status = ImportItemStatus.Conflict;
        Diagnostic = reason;
    }

    public void MarkFailed(string reason)
    {
        Status = ImportItemStatus.Failed;
        Diagnostic = reason;
    }
}

namespace ItWorx.KnowledgeHub.Application.Migration;

public sealed record AdapterSelection(ILeafWikiAdapter Adapter, IReadOnlyList<string> Warnings);

/// <summary>
/// <c>IImportSource.SelectAdapter()</c> from docs/17-leafwiki-migration.md. Tries every
/// registered adapter's <see cref="ILeafWikiAdapter.AnalyzeAsync"/> and picks the first
/// applicable one — a database-backed adapter is preferred over the filesystem-only
/// fallback when both could apply, since it can recover more metadata (tags,
/// authoritative hierarchy).
/// </summary>
public interface ILeafWikiAdapterCatalog
{
    Task<AdapterSelection?> SelectAdapterAsync(string sourceRootPath, SourceFingerprint fingerprint, CancellationToken cancellationToken);
}

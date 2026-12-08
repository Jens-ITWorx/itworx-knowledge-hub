namespace ItWorx.KnowledgeHub.Application.Migration;

/// <summary>
/// Read-only discovery over a mounted LeafWiki source directory
/// (docs/17-leafwiki-migration.md safety contract: "no source file is renamed,
/// normalized, repaired or touched"; "symlinks... recorded but not followed outside
/// the source root").
/// </summary>
public interface ILeafWikiSourceReader
{
    Task<SourceFingerprint> DiscoverAndFingerprintAsync(string sourceRootPath, CancellationToken cancellationToken);

    /// <summary>Opens one discovered file read-only, by the same relative path
    /// reported in <see cref="DiscoveredSourceEntry.RelativePath"/>.</summary>
    Task<Stream> OpenFileAsync(string sourceRootPath, string relativePath, CancellationToken cancellationToken);
}

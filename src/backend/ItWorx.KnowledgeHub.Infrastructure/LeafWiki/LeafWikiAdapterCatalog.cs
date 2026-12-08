using ItWorx.KnowledgeHub.Application.Migration;

namespace ItWorx.KnowledgeHub.Infrastructure.LeafWiki;

/// <summary>
/// Tries each registered adapter in preference order (a database-backed adapter first,
/// since it can recover more metadata than the filesystem-only fallback) and returns
/// the first one whose <see cref="ILeafWikiAdapter.AnalyzeAsync"/> reports it applies.
/// </summary>
public sealed class LeafWikiAdapterCatalog(IReadOnlyList<ILeafWikiAdapter> adaptersInPreferenceOrder) : ILeafWikiAdapterCatalog
{
    public async Task<AdapterSelection?> SelectAdapterAsync(string sourceRootPath, SourceFingerprint fingerprint, CancellationToken cancellationToken)
    {
        foreach (var adapter in adaptersInPreferenceOrder)
        {
            var analysis = await adapter.AnalyzeAsync(sourceRootPath, fingerprint, cancellationToken);
            if (analysis.CanHandle)
            {
                return new AdapterSelection(adapter, analysis.Warnings);
            }
        }

        return null;
    }
}

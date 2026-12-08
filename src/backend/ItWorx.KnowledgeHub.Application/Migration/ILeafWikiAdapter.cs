namespace ItWorx.KnowledgeHub.Application.Migration;

/// <summary>
/// docs/17-leafwiki-migration.md's adapter architecture:
/// <c>ILeafWikiAdapter { Analyze(); BuildPlan(); ReadItem(); }</c>. A known adapter
/// must validate its expected signature before reading semantic columns — an unknown
/// signature is a preflight blocker, never a guessed mapping.
/// </summary>
public interface ILeafWikiAdapter
{
    /// <summary>A stable, human-readable adapter identity recorded on the
    /// <c>ImportJob</c> for provenance (e.g. <c>"filesystem-markdown"</c>,
    /// <c>"synthetic-sqlite-v1"</c>).</summary>
    string Name { get; }

    Task<AdapterAnalysisResult> AnalyzeAsync(string sourceRootPath, SourceFingerprint fingerprint, CancellationToken cancellationToken);

    Task<ImportPlan> BuildPlanAsync(string sourceRootPath, SourceFingerprint fingerprint, CancellationToken cancellationToken);
}

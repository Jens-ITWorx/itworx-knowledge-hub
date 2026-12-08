using ItWorx.KnowledgeHub.Domain.Migration;

namespace ItWorx.KnowledgeHub.Application.Migration;

public enum ImportConflictClassification
{
    NoConflict = 0,
    ExactRerunDuplicate = 1,
    SamePathDifferentContent = 2,
    ExistingUserPage = 3,
    AmbiguousLink = 4,
    Unsupported = 5
}

/// <summary>
/// One page-shaped unit of the proposed import, before any target mutation
/// (docs/17-leafwiki-migration.md — "no target mutation occurs during preflight").
/// </summary>
public sealed record ImportPlanItem(
    string SourceIdentity,
    ImportSourceKind Kind,
    string SourceSha256,
    string ProposedTitle,
    string? ProposedParentSourceIdentity,
    string Markdown,
    IReadOnlyList<string> AttachmentSourcePaths,
    ImportConflictClassification Conflict,
    string? ConflictDetail);

public sealed record ImportPlan(
    string PlanHash,
    IReadOnlyList<ImportPlanItem> Items,
    IReadOnlyList<string> Warnings);

public sealed record AdapterAnalysisResult(bool CanHandle, IReadOnlyList<string> Blockers, IReadOnlyList<string> Warnings)
{
    public static AdapterAnalysisResult Applicable(IReadOnlyList<string>? warnings = null) =>
        new(true, [], warnings ?? []);

    public static AdapterAnalysisResult NotApplicable(params string[] blockers) =>
        new(false, blockers, []);
}

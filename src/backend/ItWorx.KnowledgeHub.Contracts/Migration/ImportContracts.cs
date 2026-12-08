namespace ItWorx.KnowledgeHub.Contracts.Migration;

/// <summary><see cref="SourceRelativePath"/> is resolved beneath the operator-mounted
/// imports root (<c>KnowledgeHub:Paths:Imports</c>) — never an arbitrary filesystem
/// path — so this endpoint cannot be used to read server files outside that mount.
/// </summary>
public sealed record PreflightImportRequest(string SourceRelativePath, string IdempotencyKey);

public sealed record ImportPlanItemResponse(
    string SourceIdentity,
    string Kind,
    string ProposedTitle,
    string? ProposedParentSourceIdentity,
    string Conflict,
    string? ConflictDetail);

public sealed record ImportPreflightResponse(
    string Status,
    Guid? JobId,
    string? AdapterName,
    int DiscoveredCount,
    int PlannedCount,
    IReadOnlyList<ImportPlanItemResponse> Items,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Blockers);

public sealed record ExecuteImportResponse(
    string Status,
    int Imported,
    int Skipped,
    int Failed,
    bool SourceUnchangedAfterExecution,
    IReadOnlyList<string> Diagnostics);

public sealed record RollbackImportResponse(
    string Status,
    int RemovedPages,
    int PreservedPages,
    int RemovedAttachments);

public sealed record ImportJobSummaryResponse(
    Guid Id,
    string AdapterName,
    string Status,
    int DiscoveredCount,
    int PlannedCount,
    int ImportedCount,
    int SkippedCount,
    int FailedCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt);

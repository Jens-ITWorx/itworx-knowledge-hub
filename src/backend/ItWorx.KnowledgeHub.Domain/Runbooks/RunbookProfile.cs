namespace ItWorx.KnowledgeHub.Domain.Runbooks;

/// <summary>
/// Queryable validation/risk metadata for one runbook. The actual procedure
/// (Purpose/Scope/Prerequisites/Steps/Validation/Rollback/Risks) lives in the linked
/// <c>Page</c>'s Markdown (documentType <c>Runbook</c>) — the platform displays and
/// validates structure, it never executes steps (docs/16-runbooks-and-adrs.md).
/// </summary>
public sealed class RunbookProfile
{
    private RunbookProfile(
        Guid id,
        Guid pageId,
        Guid owner,
        RunbookRiskLevel riskLevel,
        RunbookStatus status,
        bool requiresMaintenanceWindow,
        int? estimatedDurationMinutes,
        DateTimeOffset? reviewDueAt,
        DateTimeOffset? lastValidatedAt,
        Guid? validatedBy,
        long? validatedAtRevisionNumber,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        PageId = pageId;
        Owner = owner;
        RiskLevel = riskLevel;
        Status = status;
        RequiresMaintenanceWindow = requiresMaintenanceWindow;
        EstimatedDurationMinutes = estimatedDurationMinutes;
        ReviewDueAt = reviewDueAt;
        LastValidatedAt = lastValidatedAt;
        ValidatedBy = validatedBy;
        ValidatedAtRevisionNumber = validatedAtRevisionNumber;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; }

    public Guid PageId { get; }

    public Guid Owner { get; private set; }

    public RunbookRiskLevel RiskLevel { get; private set; }

    public RunbookStatus Status { get; private set; }

    public bool RequiresMaintenanceWindow { get; private set; }

    public int? EstimatedDurationMinutes { get; private set; }

    public DateTimeOffset? ReviewDueAt { get; private set; }

    public DateTimeOffset? LastValidatedAt { get; private set; }

    public Guid? ValidatedBy { get; private set; }

    /// <summary>The page revision number this runbook was last validated against. A new
    /// content revision makes prior validation stale (docs/16-runbooks-and-adrs.md) —
    /// v1 does not yet implement the "non-procedural change" exception the spec
    /// describes; see docs/adr/ADR-014-m5-project-hub-adrs-runbooks.md.</summary>
    public long? ValidatedAtRevisionNumber { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static RunbookProfile Create(
        Guid pageId,
        Guid owner,
        RunbookRiskLevel riskLevel,
        bool requiresMaintenanceWindow,
        int? estimatedDurationMinutes,
        DateTimeOffset? reviewDueAt,
        DateTimeOffset now) =>
        new(
            Guid.NewGuid(),
            pageId,
            owner,
            riskLevel,
            RunbookStatus.Draft,
            requiresMaintenanceWindow,
            estimatedDurationMinutes,
            reviewDueAt,
            lastValidatedAt: null,
            validatedBy: null,
            validatedAtRevisionNumber: null,
            now,
            now);

    public void UpdateProfile(
        Guid owner,
        RunbookRiskLevel riskLevel,
        RunbookStatus status,
        bool requiresMaintenanceWindow,
        int? estimatedDurationMinutes,
        DateTimeOffset? reviewDueAt,
        DateTimeOffset now)
    {
        Owner = owner;
        RiskLevel = riskLevel;
        Status = status;
        RequiresMaintenanceWindow = requiresMaintenanceWindow;
        EstimatedDurationMinutes = estimatedDurationMinutes;
        ReviewDueAt = reviewDueAt;
        UpdatedAt = now;
    }

    public void Validate(Guid validatedBy, long atRevisionNumber, DateTimeOffset now)
    {
        LastValidatedAt = now;
        ValidatedBy = validatedBy;
        ValidatedAtRevisionNumber = atRevisionNumber;
        UpdatedAt = now;
    }

    /// <summary>True when the linked page has been edited since the last validation (or
    /// was never validated at all) — surfaced in the UI as an explicit staleness
    /// warning, never silently hidden.</summary>
    public bool IsStaleAgainst(long currentRevisionNumber) =>
        ValidatedAtRevisionNumber is null || ValidatedAtRevisionNumber.Value != currentRevisionNumber;
}

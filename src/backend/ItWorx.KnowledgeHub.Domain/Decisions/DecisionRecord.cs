namespace ItWorx.KnowledgeHub.Domain.Decisions;

/// <summary>
/// Queryable lifecycle metadata for one Architecture Decision Record. The durable
/// reasoning (Context/Decision criteria/Options/Decision/Consequences/Validation) lives
/// in the linked <c>Page</c>'s Markdown (documentType <c>ArchitectureDecision</c>) and
/// its revision history — this profile never duplicates that content
/// (docs/16-runbooks-and-adrs.md, docs/07-domain-model.md).
/// </summary>
public sealed class DecisionRecord
{
    private DecisionRecord(
        Guid id,
        Guid workspaceId,
        Guid? projectId,
        Guid pageId,
        int decisionNumber,
        DecisionStatus status,
        DateOnly decisionDate,
        Guid? supersedesDecisionId,
        Guid? supersededByDecisionId,
        string summary,
        Guid createdBy,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        WorkspaceId = workspaceId;
        ProjectId = projectId;
        PageId = pageId;
        DecisionNumber = decisionNumber;
        Status = status;
        DecisionDate = decisionDate;
        SupersedesDecisionId = supersedesDecisionId;
        SupersededByDecisionId = supersededByDecisionId;
        Summary = summary;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; }

    public Guid WorkspaceId { get; }

    /// <summary>Nullable: an ADR may describe a workspace-wide decision that is not
    /// scoped to any single project dossier (ADR-014 decision — docs/07-domain-model.md
    /// does not explicitly mark this required or optional).</summary>
    public Guid? ProjectId { get; }

    public Guid PageId { get; }

    public int DecisionNumber { get; }

    public DecisionStatus Status { get; private set; }

    public DateOnly DecisionDate { get; private set; }

    public Guid? SupersedesDecisionId { get; private set; }

    public Guid? SupersededByDecisionId { get; private set; }

    public string Summary { get; private set; }

    public Guid CreatedBy { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static DecisionRecord Create(
        Guid workspaceId,
        Guid? projectId,
        Guid pageId,
        int decisionNumber,
        DateOnly decisionDate,
        string summary,
        Guid? supersedesDecisionId,
        Guid createdBy,
        DateTimeOffset now) =>
        new(
            Guid.NewGuid(),
            workspaceId,
            projectId,
            pageId,
            decisionNumber,
            DecisionStatus.Proposed,
            decisionDate,
            supersedesDecisionId,
            supersededByDecisionId: null,
            summary?.Trim() ?? string.Empty,
            createdBy,
            now,
            now);

    public void UpdateSummary(string summary, DateTimeOffset now)
    {
        Summary = summary?.Trim() ?? string.Empty;
        UpdatedAt = now;
    }

    public void Accept(DateTimeOffset now)
    {
        if (Status != DecisionStatus.Proposed)
        {
            throw new InvalidOperationException("Only a proposed decision can be accepted.");
        }

        Status = DecisionStatus.Accepted;
        UpdatedAt = now;
    }

    public void Reject(DateTimeOffset now)
    {
        if (Status != DecisionStatus.Proposed)
        {
            throw new InvalidOperationException("Only a proposed decision can be rejected.");
        }

        Status = DecisionStatus.Rejected;
        UpdatedAt = now;
    }

    public void Withdraw(DateTimeOffset now)
    {
        if (Status is not (DecisionStatus.Proposed or DecisionStatus.Accepted))
        {
            throw new InvalidOperationException("Only a proposed or accepted decision can be withdrawn.");
        }

        Status = DecisionStatus.Withdrawn;
        UpdatedAt = now;
    }

    /// <summary>Marks this (accepted) decision superseded by <paramref name="newDecisionId"/>
    /// — the caller is responsible for having already verified the replacement decision
    /// is itself Accepted (docs/16-runbooks-and-adrs.md: "An accepted ADR can be
    /// superseded only by another accepted ADR").</summary>
    public void MarkSupersededBy(Guid newDecisionId, DateTimeOffset now)
    {
        if (Status != DecisionStatus.Accepted)
        {
            throw new InvalidOperationException("Only an accepted decision can be superseded.");
        }

        Status = DecisionStatus.Superseded;
        SupersededByDecisionId = newDecisionId;
        UpdatedAt = now;
    }
}

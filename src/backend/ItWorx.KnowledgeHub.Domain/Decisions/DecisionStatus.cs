namespace ItWorx.KnowledgeHub.Domain.Decisions;

/// <summary>docs/16-runbooks-and-adrs.md ADR lifecycle.</summary>
public enum DecisionStatus
{
    Proposed = 0,
    Accepted = 1,
    Rejected = 2,
    Superseded = 3,
    Withdrawn = 4
}

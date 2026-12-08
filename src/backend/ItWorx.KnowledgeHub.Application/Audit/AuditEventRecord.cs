namespace ItWorx.KnowledgeHub.Application.Audit;

public enum AuditActorKind
{
    System,
    User,
    ServiceAccount
}

/// <summary>
/// An append-only security/content action record. Never carries passwords, raw tokens,
/// session identifiers or page bodies (see docs/12-auth-security.md, "Logging and
/// privacy").
/// </summary>
public sealed record AuditEventRecord(
    AuditActorKind ActorKind,
    Guid? ActorId,
    string Source,
    string Action,
    string? TargetType,
    string? TargetId,
    string Summary,
    string? CorrelationId,
    DateTimeOffset OccurredAt);

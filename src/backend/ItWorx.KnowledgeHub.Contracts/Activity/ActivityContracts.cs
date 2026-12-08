namespace ItWorx.KnowledgeHub.Contracts.Activity;

public sealed record ActivityItemResponse(
    long Id, string ActorKind, Guid? ActorId, string Source, string Action,
    string? TargetType, string? TargetId, string Summary, DateTimeOffset OccurredAt);

public sealed record ActivityListResponse(IReadOnlyList<ActivityItemResponse> Items, long? NextCursor = null);

public sealed record AdminAuditItemResponse(
    long Id, string ActorKind, Guid? ActorId, string Source, string Action,
    string? TargetType, string? TargetId, string Summary, DateTimeOffset OccurredAt, string? CorrelationId);

public sealed record AdminAuditListResponse(IReadOnlyList<AdminAuditItemResponse> Items, long? NextCursor);

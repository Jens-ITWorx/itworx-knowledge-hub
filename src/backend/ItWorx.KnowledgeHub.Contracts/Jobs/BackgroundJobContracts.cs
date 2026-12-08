using System.Text.Json;

namespace ItWorx.KnowledgeHub.Contracts.Jobs;

public sealed record QueueCourseTaggingJobRequest(Guid RootPageId, string Tag);

public sealed record QueueBackupJobRequest;

public sealed record BackgroundJobErrorResponse(string Code, string Message, Guid? ItemId);

public sealed record BackgroundJobResponse(
    Guid Id,
    Guid WorkspaceId,
    Guid ActorId,
    string Type,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? CancelRequestedAt,
    bool CancelRequested,
    int Progress,
    int Total,
    int Processed,
    int Succeeded,
    int Skipped,
    int Failed,
    IReadOnlyList<BackgroundJobErrorResponse> Errors,
    JsonElement? Result,
    string? CorrelationId,
    long Version);

public sealed record BackgroundJobListResponse(IReadOnlyList<BackgroundJobResponse> Items);

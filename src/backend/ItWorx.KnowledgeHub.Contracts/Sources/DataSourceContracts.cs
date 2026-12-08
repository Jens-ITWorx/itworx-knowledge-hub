namespace ItWorx.KnowledgeHub.Contracts.Sources;

public sealed record DataSourceResponse(Guid Id, string SourceKey, string DisplayName, string Kind, bool Enabled,
    string State, string ConfigurationState, string SyncAuthority, int ExpectedIntervalHours, DateTimeOffset? LastAttemptAt,
    DateTimeOffset? LastSuccessAt, DateTimeOffset? LastFailureAt, DateTimeOffset? DataObservedAt, long? RecordCount, string? LastErrorCode,
    string? LastCorrelationId, string ETag, IReadOnlyList<string> Actions);
public sealed record DataSourceListResponse(IReadOnlyList<DataSourceResponse> Items, string? NextCursor);
public sealed record RegisterDataSourceRequest(string SourceKey, string DisplayName, string Kind, int ExpectedIntervalHours);
public sealed record ConfigureDataSourceRequest(string DisplayName, bool Enabled, int ExpectedIntervalHours);
public sealed record ReportDataSourceRequest(bool Success, long? RecordCount, string? ErrorCode, string? CorrelationId);

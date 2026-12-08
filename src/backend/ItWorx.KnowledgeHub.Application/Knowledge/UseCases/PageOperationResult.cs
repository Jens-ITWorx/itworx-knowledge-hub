namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public enum PageOperationStatus
{
    Success,
    NotFound,
    Trashed,
    ConcurrencyConflict,
    ValidationFailed,
    Cycle
}

public sealed record PageOperationResult(PageOperationStatus Status, string? ETag, IReadOnlyList<string> Errors)
{
    public static PageOperationResult Success(string etag) =>
        new(PageOperationStatus.Success, etag, []);

    public static PageOperationResult Failure(PageOperationStatus status, IReadOnlyList<string>? errors = null) =>
        new(status, null, errors ?? []);
}

namespace ItWorx.KnowledgeHub.Application.Common;

/// <summary>Shared outcome shape for Projects/Decisions/Runbooks use cases — mirrors
/// <c>Knowledge.UseCases.PageOperationResult</c>'s established pattern without
/// duplicating it per module.</summary>
public enum OperationStatus
{
    Success,
    NotFound,
    ConcurrencyConflict,
    ValidationFailed,
    InvalidTransition
}

public sealed record OperationResult(OperationStatus Status, string? ETag, IReadOnlyList<string> Errors)
{
    public static OperationResult Success(string? etag = null) => new(OperationStatus.Success, etag, []);

    public static OperationResult Failure(OperationStatus status, IReadOnlyList<string>? errors = null) =>
        new(status, null, errors ?? []);
}

/// <summary>A result that also carries a created/loaded value (e.g. a new entity's ID)
/// on success. Factory methods live on the non-generic <see cref="OperationResultValue"/>
/// helper, not on this generic type itself, since CA1000 forbids static members on
/// generic types; call-site type inference (<c>OperationResultValue.Success(value)</c>)
/// reads the same as a static member would.</summary>
public sealed record OperationResultValue<T>(OperationStatus Status, T? Value, string? ETag, IReadOnlyList<string> Errors);

public static class OperationResultValue
{
    public static OperationResultValue<T> Success<T>(T value, string? etag = null) =>
        new(OperationStatus.Success, value, etag, []);

    public static OperationResultValue<T> Failure<T>(OperationStatus status, IReadOnlyList<string>? errors = null) =>
        new(status, default, null, errors ?? []);
}

/// <summary>Thrown by a repository's <c>SaveChangesAsync</c> when an entity loaded for
/// update via an expected ETag changed underneath the current unit of work — the same
/// pattern as <c>Knowledge.IPageRepository.ConcurrencyConflictException</c>, shared here
/// across the Projects/Decisions/Runbooks repositories.</summary>
public sealed class ConcurrencyConflictException(Guid entityId) : Exception($"Entity {entityId} was modified by another request.")
{
    public Guid EntityId { get; } = entityId;
}

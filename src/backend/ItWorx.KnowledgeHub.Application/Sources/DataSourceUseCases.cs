using System.Globalization;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Domain.Sources;

namespace ItWorx.KnowledgeHub.Application.Sources;

public sealed class DataSourceUseCases(IDataSourceRepository sources, TimeProvider clock)
{
    public Task<IReadOnlyList<DataSource>> ListAsync(Guid workspaceId, Guid? afterId, int limit, CancellationToken cancellationToken) =>
        sources.ListAsync(workspaceId, afterId, limit, cancellationToken);

    public async Task<OperationResultValue<DataSource>> RegisterAsync(Guid workspaceId, string key, string name, string kind, int intervalHours, Guid actorId, string? correlationId, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<DataSourceKind>(kind, out var parsedKind) || !Enum.IsDefined(parsedKind))
            return OperationResultValue.Failure<DataSource>(OperationStatus.ValidationFailed);
        // This key is owned by the inventory importer. A generic registration
        // could otherwise label its observations as a different source kind.
        if (string.Equals(key, "inventory:default", StringComparison.OrdinalIgnoreCase))
            return OperationResultValue.Failure<DataSource>(OperationStatus.ValidationFailed);
        DataSource source;
        try { source = DataSource.Create(workspaceId, key, name, parsedKind, intervalHours, clock.GetUtcNow()); }
        catch (ArgumentException) { return OperationResultValue.Failure<DataSource>(OperationStatus.ValidationFailed); }
        sources.Add(source);
        return await sources.SaveAsync(Audit(source, actorId, "source.registered", correlationId), cancellationToken)
            ? OperationResultValue.Success(source) : OperationResultValue.Failure<DataSource>(OperationStatus.ConcurrencyConflict);
    }

    public async Task<OperationResultValue<DataSource>> ConfigureAsync(Guid workspaceId, Guid id, string expectedVersion, string name, bool enabled, int intervalHours, Guid actorId, string? correlationId, CancellationToken cancellationToken)
    {
        var source = await sources.FindAsync(workspaceId, id, cancellationToken);
        if (source is null) return OperationResultValue.Failure<DataSource>(OperationStatus.NotFound);
        if (expectedVersion != source.Version.ToString(CultureInfo.InvariantCulture)) return OperationResultValue.Failure<DataSource>(OperationStatus.ConcurrencyConflict);
        try { source.Configure(name, enabled, intervalHours); }
        catch (ArgumentException) { return OperationResultValue.Failure<DataSource>(OperationStatus.ValidationFailed); }
        return await sources.SaveAsync(Audit(source, actorId, "source.configured", correlationId), cancellationToken)
            ? OperationResultValue.Success(source) : OperationResultValue.Failure<DataSource>(OperationStatus.ConcurrencyConflict);
    }

    public async Task<OperationResultValue<DataSource>> ReportAsync(Guid workspaceId, Guid id, string expectedVersion, bool success, long? records, string? errorCode, string? runCorrelationId, Guid actorId, string? correlationId, CancellationToken cancellationToken)
    {
        var source = await sources.FindAsync(workspaceId, id, cancellationToken);
        if (source is null) return OperationResultValue.Failure<DataSource>(OperationStatus.NotFound);
        if (expectedVersion != source.Version.ToString(CultureInfo.InvariantCulture)) return OperationResultValue.Failure<DataSource>(OperationStatus.ConcurrencyConflict);
        try { source.Observe(success, records, errorCode, runCorrelationId, clock.GetUtcNow()); }
        catch (ArgumentException) { return OperationResultValue.Failure<DataSource>(OperationStatus.ValidationFailed); }
        return await sources.SaveAsync(Audit(source, actorId, "source.observation-recorded", correlationId), cancellationToken)
            ? OperationResultValue.Success(source) : OperationResultValue.Failure<DataSource>(OperationStatus.ConcurrencyConflict);
    }

    private AuditEventRecord Audit(DataSource source, Guid actorId, string action, string? correlationId) =>
        new(AuditActorKind.User, actorId, "web", action, "data-source", source.Id.ToString(), "Bronregistratie gewijzigd.", correlationId, clock.GetUtcNow());
}

using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Operations;
using ItWorx.KnowledgeHub.Application.Platform;
using ItWorx.KnowledgeHub.Application.Sources;
using ItWorx.KnowledgeHub.Domain.Sources;

namespace ItWorx.KnowledgeHub.Application.Infrastructure.UseCases;

public sealed record SynchronizeInfrastructureInventoryCommand(
    Guid WorkspaceId,
    InventorySnapshotInput Snapshot,
    Guid? ActorId,
    AuditActorKind ActorKind,
    string Source,
    string? CorrelationId);

public sealed class SynchronizeInfrastructureInventoryUseCase(
    IInfrastructureRepository infrastructure,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider,
    PlatformMetrics? metrics = null,
    IDataSourceRepository? sources = null,
    IPlatformSettingsReader? settings = null)
{
    public async Task<OperationResultValue<InventorySyncResult>> ExecuteAsync(
        SynchronizeInfrastructureInventoryCommand command,
        CancellationToken cancellationToken)
    {
        using var measurement = metrics?.Start("inventory");
        var now = timeProvider.GetUtcNow();
        if (command.Snapshot.CapturedAt > now + ItWorx.KnowledgeHub.Domain.Infrastructure.InventorySnapshot.MaxClockSkew || command.CorrelationId?.Length > 100 || command.CorrelationId?.Any(char.IsControl) == true)
            return OperationResultValue.Failure<InventorySyncResult>(OperationStatus.ValidationFailed, ["Ongeldige observatietijd of correlatie."]);
        if (string.IsNullOrWhiteSpace(command.Snapshot.SourceKey)
            || string.IsNullOrWhiteSpace(command.Snapshot.SourceHash))
        {
            return OperationResultValue.Failure<InventorySyncResult>(
                OperationStatus.ValidationFailed, ["Bron-ID en bronhash zijn verplicht."]);
        }

        if (HasDuplicateKeys(command.Snapshot.Hosts.Select(host => host.SourceKey))
            || HasDuplicateKeys(command.Snapshot.Services.Select(service => service.SourceKey)))
        {
            return OperationResultValue.Failure<InventorySyncResult>(
                OperationStatus.ValidationFailed, ["De inventaris bevat dubbele bron-ID's."]);
        }

        var registeredSource = sources is null ? null : await sources.FindByKeyAsync(command.WorkspaceId, "inventory:default", cancellationToken);
        if (registeredSource is { Enabled: false } or { Kind: not DataSourceKind.Inventory })
            return OperationResultValue.Failure<InventorySyncResult>(OperationStatus.InvalidTransition, ["Deze inventarisbron is uitgeschakeld."]);
        InventorySyncResult result;
        try
        {
            result = await infrastructure.ApplySnapshotAsync(command.WorkspaceId, command.Snapshot, now, cancellationToken);
        }
        catch (StaleInventorySnapshotException)
        {
            return OperationResultValue.Failure<InventorySyncResult>(OperationStatus.InvalidTransition, ["De snapshot is ouder dan de actuele inventaris."]);
        }
        catch (InactiveInventorySourceException)
        {
            return OperationResultValue.Failure<InventorySyncResult>(OperationStatus.InvalidTransition, ["Deze inventarisbron is uitgeschakeld of ongeldig."]);
        }

        if (sources is not null)
        {
            // The snapshot lock has been released. A concurrent identical import may
            // have registered the source while this request waited for that lock.
            var source = registeredSource ?? await sources.FindByKeyAsync(command.WorkspaceId, "inventory:default", cancellationToken);
            if (source is null)
            {
                var cadence = settings is null ? 24 : (await settings.GetEffectiveAsync(cancellationToken)).Values.InventoryFreshnessPolicy.WarningAfterHours;
                source = DataSource.Create(command.WorkspaceId, "inventory:default", "Infrastructuurinventaris", DataSourceKind.Inventory, cadence, now);
                sources.Add(source);
            }
            if (source is { Enabled: false } or { Kind: not DataSourceKind.Inventory })
                throw new InvalidOperationException("Inventaris verwerkt; de bronregistratie is inmiddels gewijzigd.");
            if (!result.AlreadyImported || source.DataObservedAt is null)
            {
                source.Observe(true, command.Snapshot.Services.Count, null, command.CorrelationId, now, NotAfter(command.Snapshot.CapturedAt, now));
                if (!await sources.SaveAsync(null, cancellationToken))
                {
                    // A competing import can still win the registration/update race
                    // after the read above. Accept it only if the persisted enabled
                    // source already carries at least this capture's evidence.
                    var persisted = await sources.FindByKeyAsync(command.WorkspaceId, "inventory:default", cancellationToken);
                    if (persisted is not { Enabled: true, Kind: DataSourceKind.Inventory })
                        throw new InvalidOperationException("Inventaris verwerkt; bronregistratie gewijzigd. Dezelfde snapshot kan veilig opnieuw worden aangeboden.");
                    if (persisted.DataObservedAt is null || persisted.DataObservedAt < command.Snapshot.CapturedAt)
                    {
                        var observedAt = timeProvider.GetUtcNow();
                        persisted.Observe(true, command.Snapshot.Services.Count, null, command.CorrelationId,
                            observedAt, NotAfter(command.Snapshot.CapturedAt, observedAt));
                        if (!await sources.SaveAsync(null, cancellationToken))
                        {
                            persisted = await sources.FindByKeyAsync(command.WorkspaceId, "inventory:default", cancellationToken);
                            if (persisted is not { Enabled: true, Kind: DataSourceKind.Inventory } || persisted.DataObservedAt is null || persisted.DataObservedAt < command.Snapshot.CapturedAt)
                                throw new InvalidOperationException("Inventaris verwerkt; bronregistratie gewijzigd. Dezelfde snapshot kan veilig opnieuw worden aangeboden.");
                        }
                    }
                }
            }
        }

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                command.ActorKind, command.ActorId, command.Source, "infrastructure.inventory-synchronized",
                "inventory-snapshot", result.SnapshotId.ToString(),
                result.AlreadyImported
                    ? $"Inventarissnapshot '{command.Snapshot.SourceKey}' idempotent herkend."
                    : $"Inventarissnapshot '{command.Snapshot.SourceKey}' verwerkt: {result.AddedServices} nieuw, {result.UpdatedServices} bijgewerkt, {result.MissingServices} ontbrekend.",
                command.CorrelationId, timeProvider.GetUtcNow()),
            cancellationToken);

        measurement?.Complete(command.Snapshot.Services.Count);
        return OperationResultValue.Success(result);
    }

    private static bool HasDuplicateKeys(IEnumerable<string> keys)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return keys.Any(key => string.IsNullOrWhiteSpace(key) || !seen.Add(key.Trim()));
    }

    /// <summary>A capture accepted within <see cref="ItWorx.KnowledgeHub.Domain.Infrastructure.InventorySnapshot.MaxClockSkew"/>
    /// can be slightly ahead of the server clock; the source's data time never lies after
    /// its own observation time, so it is capped there. The snapshot keeps the original.</summary>
    private static DateTimeOffset NotAfter(DateTimeOffset value, DateTimeOffset limit) => value > limit ? limit : value;
}

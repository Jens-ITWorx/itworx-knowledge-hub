using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Infrastructure;

namespace ItWorx.KnowledgeHub.Application.Infrastructure.UseCases;

public sealed record CuratedServiceProfileInput(
    string SourceKey,
    string? DisplayName,
    string? Summary,
    string? Category,
    string? Purpose,
    string? RepositoryUrl,
    string? LiveUrl,
    IReadOnlyList<string> Tags,
    bool Reviewed,
    bool Archived);

public sealed record ImportCuratedInventoryPackageCommand(
    Guid WorkspaceId,
    InventorySnapshotInput Inventory,
    IReadOnlyList<CuratedServiceProfileInput> Services,
    Guid ActorId,
    string? CorrelationId);

public sealed record CuratedInventoryImportResult(
    InventorySyncResult Inventory,
    int CreatedEditorialProfiles,
    int ConfirmedServices,
    int ArchivedServices);

public sealed class ImportCuratedInventoryPackageUseCase(
    IInfrastructureRepository infrastructure,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<OperationResultValue<CuratedInventoryImportResult>> ExecuteAsync(
        ImportCuratedInventoryPackageCommand command,
        CancellationToken cancellationToken)
    {
        var inventoryKeys = command.Inventory.Services
            .Select(service => service.SourceKey.Trim())
            .ToHashSet(StringComparer.Ordinal);
        var duplicateProfiles = command.Services
            .GroupBy(profile => profile.SourceKey.Trim(), StringComparer.Ordinal)
            .Any(group => group.Count() > 1);
        if (duplicateProfiles || command.Services.Any(profile => !inventoryKeys.Contains(profile.SourceKey.Trim())))
        {
            return OperationResultValue.Failure<CuratedInventoryImportResult>(
                OperationStatus.ValidationFailed,
                ["Elk redactioneel profiel moet uniek zijn en naar een service in dezelfde inventarissnapshot verwijzen."]);
        }

        var now = timeProvider.GetUtcNow();
        var sync = await infrastructure.ApplySnapshotAsync(
            command.WorkspaceId, command.Inventory, now, cancellationToken);
        var graphs = await infrastructure.ListServicesAsync(
            command.WorkspaceId, includeHidden: true, cancellationToken);
        var bySource = graphs.ToDictionary(graph => graph.Service.SourceKey, StringComparer.Ordinal);
        var createdProfiles = 0;
        var confirmed = 0;
        var archived = 0;

        foreach (var input in command.Services)
        {
            var graph = bySource[input.SourceKey.Trim()];
            var service = await infrastructure.FindServiceForReviewAsync(
                command.WorkspaceId, graph.Service.Id, cancellationToken);
            if (service is null)
            {
                return OperationResultValue.Failure<CuratedInventoryImportResult>(OperationStatus.NotFound);
            }

            if (input.Archived && service.Presence == InventoryPresence.Proposed)
            {
                service.Reject();
                archived++;
            }
            else if (input.Reviewed && service.Presence == InventoryPresence.Proposed)
            {
                service.Confirm();
                confirmed++;
            }

            if (graph.EditorialProfile is not null)
            {
                continue;
            }

            var profile = EditorialProfile.Create(
                command.WorkspaceId, InfrastructureObjectKind.Service, service.Id, command.ActorId, now);
            profile.Update(
                input.DisplayName, input.Summary, input.Category, input.Purpose,
                null, null, input.RepositoryUrl, input.LiveUrl, null, null,
                null, null, null, null, input.Tags,
                false, false, input.Archived, command.ActorId, now);
            infrastructure.AddEditorialProfile(profile);
            createdProfiles++;
        }

        await infrastructure.SaveChangesAsync(cancellationToken);
        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                command.ActorId,
                "web",
                "infrastructure.curated-package-imported",
                "inventory-snapshot",
                sync.SnapshotId.ToString(),
                $"Gecureerde inventaris verwerkt: {createdProfiles} profielen, {confirmed} bevestigd, {archived} gearchiveerd.",
                command.CorrelationId,
                now),
            cancellationToken);

        return OperationResultValue.Success(
            new CuratedInventoryImportResult(sync, createdProfiles, confirmed, archived));
    }
}

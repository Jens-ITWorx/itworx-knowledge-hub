using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Application.Infrastructure.Validation;
using ItWorx.KnowledgeHub.Domain.Infrastructure;

namespace ItWorx.KnowledgeHub.Application.Infrastructure.UseCases;

public sealed record UpdateInfrastructureEditorialProfileCommand(
    Guid WorkspaceId,
    InfrastructureObjectKind TargetKind,
    Guid TargetId,
    string? DisplayName,
    string? Summary,
    string? Category,
    string? Purpose,
    Guid? OwnerId,
    Guid? ProjectId,
    string? RepositoryUrl,
    string? LiveUrl,
    string? BackupStatus,
    string? MonitoringUrl,
    string? MaintenanceNotes,
    string? KnownRisks,
    string? UpdateProcedure,
    string? RollbackProcedure,
    IReadOnlyList<string>? Tags,
    bool IsFavorite,
    bool IsHidden,
    bool IsArchived,
    string ExpectedETag,
    Guid ActorId,
    string? CorrelationId);

public sealed class UpdateInfrastructureEditorialProfileUseCase(
    IInfrastructureRepository infrastructure,
    EditorialProfileValidator validator,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<OperationResultValue<Guid>> ExecuteAsync(
        UpdateInfrastructureEditorialProfileCommand command,
        CancellationToken cancellationToken)
    {
        if (!await infrastructure.TargetExistsAsync(
                command.WorkspaceId, command.TargetKind, command.TargetId, cancellationToken))
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.NotFound);
        }

        var errors = await validator.ValidateAsync(
            command.WorkspaceId, command.DisplayName, command.Summary, command.Category, command.Purpose,
            command.OwnerId, command.ProjectId, command.RepositoryUrl, command.LiveUrl, command.BackupStatus,
            command.MonitoringUrl, command.MaintenanceNotes, command.KnownRisks, command.UpdateProcedure,
            command.RollbackProcedure, command.Tags, cancellationToken);
        if (errors.Count > 0)
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.ValidationFailed, errors);
        }

        var now = timeProvider.GetUtcNow();
        var profile = await infrastructure.FindEditorialProfileForUpdateAsync(
            command.WorkspaceId, command.TargetKind, command.TargetId, command.ExpectedETag, cancellationToken);

        if (profile is null)
        {
            if (!string.Equals(command.ExpectedETag, "0", StringComparison.Ordinal))
            {
                return OperationResultValue.Failure<Guid>(OperationStatus.ConcurrencyConflict);
            }

            profile = EditorialProfile.Create(command.WorkspaceId, command.TargetKind, command.TargetId, command.ActorId, now);
            infrastructure.AddEditorialProfile(profile);
        }

        profile.Update(
            command.DisplayName, command.Summary, command.Category, command.Purpose, command.OwnerId, command.ProjectId,
            command.RepositoryUrl, command.LiveUrl, command.BackupStatus, command.MonitoringUrl,
            command.MaintenanceNotes, command.KnownRisks, command.UpdateProcedure, command.RollbackProcedure,
            command.Tags, command.IsFavorite, command.IsHidden, command.IsArchived, command.ActorId, now);

        try
        {
            await infrastructure.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return OperationResultValue.Failure<Guid>(OperationStatus.ConcurrencyConflict);
        }

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User, command.ActorId, "web", "infrastructure.editorial-profile-updated",
                command.TargetKind.ToString().ToLowerInvariant(), command.TargetId.ToString(),
                "Redactioneel infrastructuurprofiel bijgewerkt.", command.CorrelationId, now),
            cancellationToken);

        var etag = await infrastructure.GetEditorialETagAsync(profile.Id, cancellationToken);
        return OperationResultValue.Success(profile.Id, etag);
    }
}

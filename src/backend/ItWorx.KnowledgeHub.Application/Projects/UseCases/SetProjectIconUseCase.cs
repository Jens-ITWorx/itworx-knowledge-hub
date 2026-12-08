using ItWorx.KnowledgeHub.Application.Attachments;
using ItWorx.KnowledgeHub.Application.Attachments.UseCases;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Common;
using ItWorx.KnowledgeHub.Domain.Automation;

namespace ItWorx.KnowledgeHub.Application.Projects.UseCases;

public enum SetProjectIconStatus
{
    Success,
    NotFound,
    ConcurrencyConflict,
    TooLarge,
    EmptyFile,
    InvalidFilename,
    Rejected
}

public sealed record SetProjectIconCommand(
    Guid WorkspaceId,
    Guid ProjectId,
    Guid ActorId,
    string FileName,
    string? ContentType,
    Stream Content,
    string ExpectedETag,
    string? CorrelationId);

public sealed record SetProjectIconResult(SetProjectIconStatus Status, Guid? IconAttachmentId = null, string? ETag = null, string? Detail = null);

/// <summary>
/// Uses the shared attachment quarantine and signature pipeline, then commits the new
/// project reference, project-owned usage and audit record in one scoped unit of work.
/// Physical blobs committed before the database transaction are compensated safely
/// when that transaction fails. The current icon and one soft-deleted prior icon are
/// retained. On the next change, older project-icon metadata is removed in the same
/// transaction and its content hash is offered to the shared-reference-aware collector.
/// </summary>
public sealed class SetProjectIconUseCase(
    IProjectRepository projects,
    IAttachmentRepository attachments,
    IAttachmentBlobStore blobStore,
    OrphanedBlobGarbageCollector blobGarbageCollector,
    UploadAttachmentUseCase uploads,
    IAuditEventRecorder auditEvents,
    AttachmentContentLock contentLock,
    TimeProvider timeProvider)
{
    public const long MaximumIconBytes = 2 * 1024 * 1024;

    private static readonly IReadOnlySet<string> AllowedMediaTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "image/png", "image/jpeg", "image/gif", "image/webp"
    };

    public async Task<SetProjectIconResult> ExecuteAsync(SetProjectIconCommand command, CancellationToken cancellationToken)
    {
        if (command.WorkspaceId == Guid.Empty || command.ProjectId == Guid.Empty || command.ActorId == Guid.Empty ||
            string.IsNullOrWhiteSpace(command.ExpectedETag) || string.IsNullOrWhiteSpace(command.FileName))
        {
            return new(SetProjectIconStatus.InvalidFilename, Detail: "Ongeldige projectafbeelding.");
        }

        var currentETag = await projects.GetETagAsync(command.ProjectId, cancellationToken);
        if (currentETag is null)
            return new(SetProjectIconStatus.NotFound);
        if (!string.Equals(currentETag, command.ExpectedETag, StringComparison.Ordinal))
            return new(SetProjectIconStatus.ConcurrencyConflict);

        var project = await projects.FindForUpdateAsync(command.ProjectId, command.ExpectedETag, cancellationToken);
        if (project is null || project.WorkspaceId != command.WorkspaceId)
            return new(SetProjectIconStatus.NotFound);

        var uploaded = await uploads.ExecuteAsync(new UploadAttachmentCommand(
            command.WorkspaceId,
            AttachmentOwner.ForProject(command.ProjectId),
            command.FileName,
            command.ContentType,
            command.Content,
            command.ActorId,
            command.CorrelationId,
            DeferPersistence: true,
            MaximumUploadBytes: MaximumIconBytes,
            AllowedMediaTypes: AllowedMediaTypes), cancellationToken);

        if (uploaded.Status != UploadAttachmentStatus.Success || uploaded.ReferenceId is null)
        {
            return uploaded.Status switch
            {
                UploadAttachmentStatus.ProjectNotFound => new(SetProjectIconStatus.NotFound),
                UploadAttachmentStatus.TooLarge => new(SetProjectIconStatus.TooLarge, Detail: uploaded.Detail),
                UploadAttachmentStatus.EmptyFile => new(SetProjectIconStatus.EmptyFile),
                UploadAttachmentStatus.InvalidFilename => new(SetProjectIconStatus.InvalidFilename, Detail: uploaded.Detail),
                UploadAttachmentStatus.Rejected => new(SetProjectIconStatus.Rejected, Detail: uploaded.Detail),
                _ => new(SetProjectIconStatus.Rejected, Detail: "De afbeelding kon niet worden geaccepteerd.")
            };
        }

        var now = timeProvider.GetUtcNow();
        var previousIconId = project.IconAttachmentReferenceId;
        var priorUsages = await attachments.GetUsagesForProjectAsync(project.Id, cancellationToken);
        var obsoleteBlobHashes = new List<string>();
        foreach (var usage in priorUsages)
        {
            var reference = await attachments.FindReferenceAsync(usage.AttachmentReferenceId, cancellationToken);
            if (usage.AttachmentReferenceId == previousIconId)
            {
                // Keep one prior reference during normal attachment retention, but
                // revoke its content immediately after the project changes icons.
                reference?.Trash(now);
                continue;
            }

            attachments.RemoveUsage(usage);
            if (reference is not null && !await attachments.HasOtherUsagesAsync(reference.Id, usage.Id, cancellationToken))
            {
                obsoleteBlobHashes.Add(reference.BlobSha256);
                attachments.RemoveReference(reference);
            }
        }

        project.SetIconAttachment(uploaded.ReferenceId.Value, now);
        auditEvents.Add(new AuditEventRecord(
            AuditActorKind.User,
            command.ActorId,
            "web",
            "project.icon-updated",
            "project",
            project.Id.ToString(),
            "Projectpictogram bijgewerkt.",
            command.CorrelationId,
            now));

        try
        {
            await projects.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            await CompensateNewBlobAsync(uploaded);
            return new(SetProjectIconStatus.ConcurrencyConflict);
        }
        catch (Exception)
        {
            await CompensateNewBlobAsync(uploaded);
            throw;
        }

        // Database references are gone before this lock-serialized collector checks
        // whether another workspace attachment still uses the old content hash.
        if (obsoleteBlobHashes.Count > 0)
            await blobGarbageCollector.CollectAsync(obsoleteBlobHashes, CancellationToken.None);

        var updatedETag = await projects.GetETagAsync(project.Id, cancellationToken);
        return new(SetProjectIconStatus.Success, uploaded.ReferenceId.Value, updatedETag);
    }

    private async Task CompensateNewBlobAsync(UploadAttachmentResult uploaded)
    {
        if (!uploaded.NewBlobCommitted || uploaded.BlobSha256 is null)
            return;

        using var lease = await contentLock.AcquireAsync(uploaded.BlobSha256, CancellationToken.None);
        var unreferenced = await attachments.FindUnreferencedBlobHashesAsync([uploaded.BlobSha256], CancellationToken.None);
        if (unreferenced.Contains(uploaded.BlobSha256, StringComparer.Ordinal))
            await blobStore.DeleteVerifiedAsync(uploaded.BlobSha256, CancellationToken.None);
    }
}

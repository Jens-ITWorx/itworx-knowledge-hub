using ItWorx.KnowledgeHub.Domain.Attachments;

namespace ItWorx.KnowledgeHub.Application.Attachments.UseCases;

public sealed record PageAttachmentResult(AttachmentReference Reference, AttachmentBlob? Blob);

public sealed class GetPageAttachmentsUseCase(IAttachmentRepository attachments)
{
    public async Task<IReadOnlyList<PageAttachmentResult>> ExecuteAsync(Guid pageId, CancellationToken cancellationToken)
    {
        var references = await attachments.GetReferencesForPageAsync(pageId, cancellationToken);
        var blobs = await attachments.FindBlobsAsync(
            references.Select(reference => reference.BlobSha256).Distinct().ToList(), cancellationToken);

        return references
            .Select(reference => new PageAttachmentResult(reference, blobs.GetValueOrDefault(reference.BlobSha256)))
            .ToList();
    }
}

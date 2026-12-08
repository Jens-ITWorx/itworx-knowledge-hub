namespace ItWorx.KnowledgeHub.Contracts.Attachments;

public sealed record AttachmentSummary(
    Guid Id,
    string Filename,
    string MediaType,
    string DeliveryPolicy,
    long ByteLength,
    string? Description,
    string? AltText,
    DateTimeOffset CreatedAt);

public sealed record AttachmentListResponse(IReadOnlyList<AttachmentSummary> Items);

using ItWorx.KnowledgeHub.Domain.Attachments;

namespace ItWorx.KnowledgeHub.Application.Attachments;

public sealed record SignatureDetectionResult(
    string DetectedMediaType,
    AttachmentDeliveryPolicy DeliveryPolicy,
    bool DeclaredTypeMismatch);

/// <summary>
/// Detects a file's real content type from its byte signature rather than trusting the
/// caller-declared MIME type or file extension alone
/// (docs/13-attachments.md — "detect known signatures", "compare declared type,
/// extension and detected type").
/// </summary>
public interface IContentSignatureDetector
{
    SignatureDetectionResult Detect(ReadOnlySpan<byte> prefix, string? declaredContentType, string? extension);
}

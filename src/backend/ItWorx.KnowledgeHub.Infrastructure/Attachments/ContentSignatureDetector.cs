using System.Text;
using ItWorx.KnowledgeHub.Application.Attachments;
using ItWorx.KnowledgeHub.Domain.Attachments;

namespace ItWorx.KnowledgeHub.Infrastructure.Attachments;

/// <summary>
/// Byte-signature ("magic number") detection (docs/13-attachments.md). Deliberately
/// signature-first: the declared content type and file extension are only used as a
/// fallback for formats with no reliable magic number (plain text, some config/office
/// formats) and are never trusted to override a detected dangerous signature.
/// </summary>
public sealed class ContentSignatureDetector : IContentSignatureDetector
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] Gif87Signature = "GIF87a"u8.ToArray();
    private static readonly byte[] Gif89Signature = "GIF89a"u8.ToArray();
    private static readonly byte[] RiffSignature = "RIFF"u8.ToArray();
    private static readonly byte[] WebpTag = "WEBP"u8.ToArray();
    private static readonly byte[] PdfSignature = "%PDF-"u8.ToArray();
    private static readonly byte[] ZipSignature = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] ZipEmptySignature = [0x50, 0x4B, 0x05, 0x06];
    private static readonly byte[] OleCompoundSignature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
    private static readonly byte[] GzipSignature = [0x1F, 0x8B];
    private static readonly byte[] SevenZipSignature = [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C];
    private static readonly byte[] MsDosExeSignature = "MZ"u8.ToArray();
    private static readonly byte[] ElfSignature = [0x7F, 0x45, 0x4C, 0x46];

    private static readonly HashSet<string> RejectedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".com", ".bat", ".cmd", ".sh", ".ps1", ".msi", ".scr", ".js", ".vbs",
        ".html", ".htm", ".svg", ".xhtml"
    };

    public SignatureDetectionResult Detect(ReadOnlySpan<byte> prefix, string? declaredContentType, string? extension)
    {
        if (StartsWith(prefix, PngSignature))
        {
            return Result("image/png", AttachmentDeliveryPolicy.InlinePreviewEligible, declaredContentType);
        }

        if (StartsWith(prefix, JpegSignature))
        {
            return Result("image/jpeg", AttachmentDeliveryPolicy.InlinePreviewEligible, declaredContentType);
        }

        if (StartsWith(prefix, Gif87Signature) || StartsWith(prefix, Gif89Signature))
        {
            return Result("image/gif", AttachmentDeliveryPolicy.InlinePreviewEligible, declaredContentType);
        }

        if (StartsWith(prefix, RiffSignature) && prefix.Length >= 12 && prefix.Slice(8, 4).SequenceEqual(WebpTag))
        {
            return Result("image/webp", AttachmentDeliveryPolicy.InlinePreviewEligible, declaredContentType);
        }

        if (StartsWith(prefix, PdfSignature))
        {
            return Result("application/pdf", AttachmentDeliveryPolicy.DownloadOnly, declaredContentType);
        }

        // A zip-based Office document (.docx/.xlsx/.pptx) is byte-identical at the
        // signature level to a plain zip archive — both are DownloadOnly, so no
        // further disambiguation is needed for policy purposes.
        if (StartsWith(prefix, ZipSignature) || StartsWith(prefix, ZipEmptySignature))
        {
            return Result("application/zip", AttachmentDeliveryPolicy.DownloadOnly, declaredContentType);
        }

        if (StartsWith(prefix, OleCompoundSignature))
        {
            return Result("application/x-ole-compound", AttachmentDeliveryPolicy.DownloadOnly, declaredContentType);
        }

        if (StartsWith(prefix, GzipSignature))
        {
            return Result("application/gzip", AttachmentDeliveryPolicy.DownloadOnly, declaredContentType);
        }

        if (StartsWith(prefix, SevenZipSignature))
        {
            return Result("application/x-7z-compressed", AttachmentDeliveryPolicy.DownloadOnly, declaredContentType);
        }

        // Executables are rejected outright regardless of what the caller declared
        // (docs/13-attachments.md: "never execute uploaded content").
        if (StartsWith(prefix, MsDosExeSignature) || StartsWith(prefix, ElfSignature))
        {
            return Result("application/x-executable", AttachmentDeliveryPolicy.Rejected, declaredContentType);
        }

        if (LooksLikeMarkup(prefix, out var markupType))
        {
            // HTML and SVG are rejected in v1 regardless of extension/declared type —
            // both are live, script-capable content with no inline-sandboxing story
            // yet (docs/13-attachments.md: "SVG is not rendered inline in v1").
            return Result(markupType, AttachmentDeliveryPolicy.Rejected, declaredContentType);
        }

        if (extension is not null && RejectedExtensions.Contains(extension))
        {
            // The signature itself was inconclusive (e.g. an empty or oddly-formed
            // script file), but the extension unambiguously names a rejected category
            // — reject on extension alone rather than let it through as "unknown".
            return Result("application/octet-stream", AttachmentDeliveryPolicy.Rejected, declaredContentType);
        }

        if (LooksLikePlainText(prefix))
        {
            return Result("text/plain", AttachmentDeliveryPolicy.DownloadOnly, declaredContentType);
        }

        return Result("application/octet-stream", AttachmentDeliveryPolicy.DownloadOnly, declaredContentType);
    }

    private static SignatureDetectionResult Result(string detected, AttachmentDeliveryPolicy policy, string? declared)
    {
        var mismatch = !string.IsNullOrWhiteSpace(declared)
            && !declared.Equals(detected, StringComparison.OrdinalIgnoreCase)
            && !declared.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase);
        return new SignatureDetectionResult(detected, policy, mismatch);
    }

    private static bool StartsWith(ReadOnlySpan<byte> data, byte[] signature) =>
        data.Length >= signature.Length && data[..signature.Length].SequenceEqual(signature);

    private static bool LooksLikeMarkup(ReadOnlySpan<byte> prefix, out string mediaType)
    {
        var sample = Encoding.ASCII.GetString(prefix[..Math.Min(prefix.Length, 512)]).TrimStart();

        if (sample.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) && sample.Contains("<svg", StringComparison.OrdinalIgnoreCase))
        {
            mediaType = "image/svg+xml";
            return true;
        }

        if (sample.StartsWith("<svg", StringComparison.OrdinalIgnoreCase))
        {
            mediaType = "image/svg+xml";
            return true;
        }

        if (sample.StartsWith("<!doctype html", StringComparison.OrdinalIgnoreCase)
            || sample.StartsWith("<html", StringComparison.OrdinalIgnoreCase))
        {
            mediaType = "text/html";
            return true;
        }

        mediaType = string.Empty;
        return false;
    }

    private static bool LooksLikePlainText(ReadOnlySpan<byte> prefix)
    {
        foreach (var b in prefix)
        {
            // Allow common whitespace control characters; anything else in the C0
            // control range (besides tab/LF/CR) indicates binary content.
            if (b < 0x20 && b is not (0x09 or 0x0A or 0x0D))
            {
                return false;
            }
        }

        return true;
    }
}

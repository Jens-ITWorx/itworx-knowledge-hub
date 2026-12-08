namespace ItWorx.KnowledgeHub.Domain.Attachments;

/// <summary>
/// How a blob's detected content is allowed to be delivered to a browser
/// (docs/13-attachments.md — "never execute uploaded content"). Determined once at
/// upload time from the detected signature, never from the caller-declared type alone.
/// </summary>
public enum AttachmentDeliveryPolicy
{
    /// <summary>A known-safe raster image; eligible for inline preview.</summary>
    InlinePreviewEligible = 0,

    /// <summary>Safe to store and serve, but only as a download
    /// (Content-Disposition: attachment) — PDFs, Office documents, plain text,
    /// archives, configuration files.</summary>
    DownloadOnly = 1,

    /// <summary>Rejected outright at upload time — HTML, SVG, scripts and
    /// executables (docs/13-attachments.md: "HTML/SVG/script/executable:
    /// download-only or reject according to policy" — this product rejects them,
    /// since it has no inline-sandboxing story yet).</summary>
    Rejected = 2
}

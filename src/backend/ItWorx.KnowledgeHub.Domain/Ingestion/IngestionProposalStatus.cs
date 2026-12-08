namespace ItWorx.KnowledgeHub.Domain.Ingestion;

public enum IngestionProposalStatus
{
    Received,
    Analyzing,
    ReadyForReview,
    ChangesRequested,
    Approved,
    Publishing,
    Published,
    Rejected,
    Failed
}

/// <summary>Stable processing steps, deliberately distinct from proposal lifecycle state.</summary>
public enum IngestionProcessingStage
{
    Receive,
    Scan,
    Extract,
    Normalize,
    Retrieve,
    Compare,
    Compose,
    Publish
}

/// <summary>The only two publication effects an intake proposal may request.</summary>
public enum IngestionMutationKind
{
    CreatePage,
    UpdatePage
}

/// <summary>
/// Persisted, reviewer-visible publication data. It deliberately contains no source
/// bytes, paths, URLs, credentials or arbitrary destination lookup expression.
/// </summary>
public sealed class IngestionPublication
{
    private IngestionPublication() { }

    private IngestionPublication(IngestionMutationKind mutationKind, string title, string markdown,
        string documentType, string documentStatus, Guid? parentPageId, Guid? targetPageId, string? expectedTargetETag)
    {
        MutationKind = mutationKind;
        Title = title;
        Markdown = markdown;
        DocumentType = documentType;
        DocumentStatus = documentStatus;
        ParentPageId = parentPageId;
        TargetPageId = targetPageId;
        ExpectedTargetETag = expectedTargetETag;
    }

    public IngestionMutationKind MutationKind { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Markdown { get; private set; } = string.Empty;
    public string DocumentType { get; private set; } = string.Empty;
    public string DocumentStatus { get; private set; } = string.Empty;
    public Guid? ParentPageId { get; private set; }
    public Guid? TargetPageId { get; private set; }
    public string? ExpectedTargetETag { get; private set; }

    public static IngestionPublication Create(IngestionMutationKind mutationKind, string title, string markdown,
        string documentType, string documentStatus, Guid? parentPageId = null, Guid? targetPageId = null,
        string? expectedTargetETag = null)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(documentType) || string.IsNullOrWhiteSpace(documentStatus))
            throw new DomainException("Publication title and metadata are required.");
        if (mutationKind == IngestionMutationKind.CreatePage && (targetPageId is not null || expectedTargetETag is not null))
            throw new DomainException("A new page cannot have a target revision.");
        if (mutationKind == IngestionMutationKind.UpdatePage && (targetPageId is null || string.IsNullOrWhiteSpace(expectedTargetETag)))
            throw new DomainException("A page update requires a target and expected revision.");
        return new IngestionPublication(mutationKind, title.Trim(), markdown ?? string.Empty, documentType.Trim(),
            documentStatus.Trim(), parentPageId, targetPageId, expectedTargetETag);
    }
}

namespace ItWorx.KnowledgeHub.Domain.Ingestion;

/// <summary>
/// A human-reviewed ingestion request. Its revision entries are append-only snapshots;
/// callers cannot alter an earlier proposal state through this aggregate.
/// </summary>
public sealed class IngestionProposal
{
    public const int DefaultMaxPublishRetries = 3;

    private readonly List<IngestionProposalRevision> revisions = [];
    private readonly List<IngestionProposalSource> sources = [];

    private IngestionProposal(Guid id, Guid workspaceId, Guid submittedByUserId, string correlationId, string manifest, int maxPublishRetries)
    {
        Id = id;
        WorkspaceId = workspaceId;
        SubmittedByUserId = submittedByUserId;
        CorrelationId = correlationId;
        Manifest = manifest;
        MaxPublishRetries = maxPublishRetries;
        Status = IngestionProposalStatus.Received;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Guid SubmittedByUserId { get; private set; }

    /// <summary>Compatibility alias for the persisted submitter. API authorization
    /// interprets it as an integration owner only for a bearer-token caller; a human
    /// submission remains a human-owned proposal without a second persisted column.</summary>
    public Guid IntegrationActorId => SubmittedByUserId;

    public string CorrelationId { get; private set; }

    public string Manifest { get; private set; }

    /// <summary>Workspace-scoped replay/idempotency key, set once by the persistence port.</summary>
    public string IdempotencyKey { get; private set; } = string.Empty;

    public string? Analysis { get; private set; }

    /// <summary>Optional while a machine proposal shell is awaiting analysis; required before publication.</summary>
    public IngestionPublication? Publication { get; private set; }

    public string? ReviewerComment { get; private set; }

    public IngestionProposalStatus Status { get; private set; }

    public long RevisionNumber { get; private set; }

    public long? ApprovedRevisionNumber { get; private set; }

    public Guid? ApprovedByUserId { get; private set; }

    public int RetryCount { get; private set; }

    public int MaxPublishRetries { get; private set; }

    public IngestionProcessingStage? FailedProcessingStage { get; private set; }

    public IngestionProposalStatus? FailedLifecycleStatus { get; private set; }

    public string? FailureErrorType { get; private set; }

    public string? FailureMessage { get; private set; }

    public bool IsRetryEligible { get; private set; }

    public Guid? PublishedPageId { get; private set; }

    public long? PublishedPageRevisionNumber { get; private set; }

    public string? PublicationIdempotencyKey { get; private set; }

    public IReadOnlyList<IngestionProposalRevision> Revisions => revisions.AsReadOnly();

    /// <summary>Immutable, safe source descriptors. Source bytes and locations never enter this aggregate.</summary>
    public IReadOnlyList<IngestionProposalSource> Sources => sources.AsReadOnly();

    public static IngestionProposal Create(
        Guid workspaceId,
        Guid submittedByUserId,
        string correlationId,
        string manifest,
        int maxPublishRetries = DefaultMaxPublishRetries)
    {
        RequireIdentifier(workspaceId, "Workspace is required.");
        RequireIdentifier(submittedByUserId, "Actor is required.");
        RequireText(correlationId, "Correlation is required.");
        RequireText(manifest, "Manifest is required.");
        if (maxPublishRetries < 0)
        {
            throw new DomainException("Retry limit cannot be negative.");
        }

        var proposal = new IngestionProposal(
            Guid.NewGuid(), workspaceId, submittedByUserId, correlationId.Trim(), manifest, maxPublishRetries);
        proposal.AppendRevision("received", submittedByUserId, DateTimeOffset.UtcNow);
        return proposal;
    }

    public void BeginAnalysis(Guid actorId, DateTimeOffset now)
    {
        Require(Status is IngestionProposalStatus.Received or IngestionProposalStatus.ChangesRequested,
            "Proposal is not ready for analysis.");
        RequireIdentifier(actorId, "Actor is required.");

        Status = IngestionProposalStatus.Analyzing;
        AppendRevision("analysis-started", actorId, now);
    }

    public void ApplyAnalysis(string analysis, Guid actorId, DateTimeOffset now)
    {
        Require(Status == IngestionProposalStatus.Analyzing, "Proposal is not awaiting analysis.");
        RequireIdentifier(actorId, "Actor is required.");
        RequireText(analysis, "Analysis is required.");

        Analysis = analysis;
        Status = IngestionProposalStatus.ReadyForReview;
        AppendRevision("analysis-applied", actorId, now);
    }

    /// <summary>Moves an explicitly authored human upload to the review queue.
    /// It does not claim that a machine analyzed the source.</summary>
    public void SubmitManualReview(Guid actorId, DateTimeOffset now)
    {
        Require(Status == IngestionProposalStatus.Received, "Proposal is not awaiting submission.");
        RequireIdentifier(actorId, "Actor is required.");
        Require(actorId == SubmittedByUserId, "Only the submitter can submit this proposal.");
        Require(Publication is not null, "Publication details are required.");
        Require(sources.Count > 0, "At least one source is required.");

        Status = IngestionProposalStatus.ReadyForReview;
        AppendRevision("manual-review-submitted", actorId, now);
    }

    public void SetPublication(IngestionPublication publication, Guid actorId, DateTimeOffset now)
    {
        Require(Status is IngestionProposalStatus.Received or IngestionProposalStatus.ChangesRequested or IngestionProposalStatus.ReadyForReview,
            "Proposal publication details cannot be changed in its current state.");
        ArgumentNullException.ThrowIfNull(publication);
        RequireIdentifier(actorId, "Actor is required.");
        Publication = publication;
        AppendRevision("publication-configured", actorId, now);
    }

    public void RequestChanges(Guid reviewerId, string comment, DateTimeOffset now)
    {
        Require(Status is IngestionProposalStatus.ReadyForReview or IngestionProposalStatus.Approved,
            "Proposal cannot be returned for review.");
        RequireIdentifier(reviewerId, "Reviewer is required.");
        RequireText(comment, "Reviewer comment is required.");

        ReviewerComment = comment;
        ApprovedByUserId = null;
        ApprovedRevisionNumber = null;
        Status = IngestionProposalStatus.ChangesRequested;
        AppendRevision("changes-requested", reviewerId, now);
    }

    /// <summary>Allows the submitting workflow to revise an unreviewed proposal while
    /// retaining a complete immutable history for the eventual human review.</summary>
    public void Edit(string? manifest, string? rationale, Guid actorId, DateTimeOffset now)
    {
        Require(Status is IngestionProposalStatus.Received or IngestionProposalStatus.ChangesRequested
            or IngestionProposalStatus.ReadyForReview or IngestionProposalStatus.Approved,
            "Proposal cannot be edited in its current state.");
        RequireIdentifier(actorId, "Actor is required.");
        if (manifest is not null)
        {
            RequireText(manifest, "Manifest is required.");
            Manifest = manifest;
        }
        if (rationale is not null) ReviewerComment = rationale;
        Require(manifest is not null || rationale is not null, "At least one change is required.");
        if (Status == IngestionProposalStatus.Approved)
        {
            ApprovedByUserId = null;
            ApprovedRevisionNumber = null;
            Status = IngestionProposalStatus.ReadyForReview;
        }
        AppendRevision("edited", actorId, now);
    }

    public void Approve(Guid reviewerId, DateTimeOffset now)
    {
        Require(Status == IngestionProposalStatus.ReadyForReview, "Proposal is not ready for review.");
        RequireIdentifier(reviewerId, "Reviewer is required.");

        Status = IngestionProposalStatus.Approved;
        ApprovedByUserId = reviewerId;
        AppendRevision("approved", reviewerId, now);
        ApprovedRevisionNumber = RevisionNumber;
    }

    public void Reject(Guid reviewerId, string comment, DateTimeOffset now)
    {
        Require(Status == IngestionProposalStatus.ReadyForReview,
            "Proposal cannot be rejected.");
        RequireIdentifier(reviewerId, "Reviewer is required.");
        RequireText(comment, "Reviewer comment is required.");

        ReviewerComment = comment;
        Status = IngestionProposalStatus.Rejected;
        AppendRevision("rejected", reviewerId, now);
    }

    public void BeginPublishing(Guid publisherId, DateTimeOffset now)
    {
        Require(Status == IngestionProposalStatus.Approved, "Proposal is not approved for publishing.");
        RequireIdentifier(publisherId, "Publisher is required.");

        Status = IngestionProposalStatus.Publishing;
        AppendRevision("publishing-started", publisherId, now);
    }

    public void MarkPublished(Guid publisherId, Guid pageId, long pageRevisionNumber, string idempotencyKey, DateTimeOffset now)
    {
        Require(Status == IngestionProposalStatus.Publishing, "Proposal is not being published.");
        RequireIdentifier(publisherId, "Publisher is required.");
        RequireIdentifier(pageId, "Published page is required.");
        Require(pageRevisionNumber > 0, "Published page revision is required.");
        RequireText(idempotencyKey, "Publication idempotency key is required.");

        Status = IngestionProposalStatus.Published;
        PublishedPageId = pageId;
        PublishedPageRevisionNumber = pageRevisionNumber;
        PublicationIdempotencyKey = idempotencyKey;
        AppendRevision("published", publisherId, now);
    }

    public void MarkFailed(
        Guid actorId,
        IngestionProcessingStage processingStage,
        string errorType,
        string safeMessage,
        DateTimeOffset now)
    {
        Require(Status is IngestionProposalStatus.Received or IngestionProposalStatus.Analyzing or IngestionProposalStatus.Publishing,
            "Proposal is not in a processing stage.");
        RequireIdentifier(actorId, "Actor is required.");
        RequireStageMatchesLifecycle(processingStage, Status);
        RequireSafeErrorType(errorType);
        RequireSafeMessage(safeMessage);

        FailedLifecycleStatus = Status;
        FailedProcessingStage = processingStage;
        FailureErrorType = errorType;
        FailureMessage = safeMessage;
        IsRetryEligible = RetryCount < MaxPublishRetries;
        Status = IngestionProposalStatus.Failed;
        AppendRevision("processing-failed", actorId, now);
    }

    public void MarkFailed(Guid actorId, DateTimeOffset now) =>
        MarkFailed(actorId, StageForCurrentLifecycle(), "processing-failed", "Processing could not complete.", now);

    public void Retry(Guid publisherId, DateTimeOffset now)
    {
        Require(Status == IngestionProposalStatus.Failed, "Proposal is not eligible for retry.");
        Require(IsRetryEligible && RetryCount < MaxPublishRetries, "Proposal retry limit has been reached.");
        RequireIdentifier(publisherId, "Publisher is required.");

        RetryCount += 1;
        Status = FailedLifecycleStatus switch
        {
            IngestionProposalStatus.Received => IngestionProposalStatus.Received,
            IngestionProposalStatus.Analyzing => IngestionProposalStatus.Analyzing,
            IngestionProposalStatus.Publishing => IngestionProposalStatus.Approved,
            _ => throw new DomainException("Proposal has no retryable processing stage.")
        };
        FailedLifecycleStatus = null;
        FailedProcessingStage = null;
        FailureErrorType = null;
        FailureMessage = null;
        IsRetryEligible = false;
        AppendRevision("retry-requested", publisherId, now);
    }

    public void ReturnToReviewForStaleTarget(Guid actorId, DateTimeOffset now)
    {
        Require(Status is IngestionProposalStatus.Approved or IngestionProposalStatus.Publishing, "Proposal is not approved or publishing.");
        RequireIdentifier(actorId, "Actor is required.");

        ApprovedByUserId = null;
        ApprovedRevisionNumber = null;
        Status = IngestionProposalStatus.ReadyForReview;
        AppendRevision("target-stale", actorId, now);
    }

    public void AddSource(string fileName, string mimeType, long byteSize, string digestSha256, string scanResult, Guid attachmentReferenceId)
    {
        Require(Status is IngestionProposalStatus.Received or IngestionProposalStatus.ChangesRequested,
            "Sources cannot be changed after review begins.");
        RequireText(fileName, "Source filename is required.");
        RequireSafeSourceFileName(fileName);
        RequireText(mimeType, "Source MIME type is required.");
        Require(byteSize >= 0, "Source byte size cannot be negative.");
        Require(digestSha256.Length == 64 && digestSha256.All(Uri.IsHexDigit), "Source digest must be SHA-256.");
        RequireText(scanResult, "Source scan result is required.");
        RequireIdentifier(attachmentReferenceId, "Source attachment reference is required.");

        sources.Add(new IngestionProposalSource(Guid.NewGuid(), fileName, mimeType, byteSize,
            digestSha256.ToLowerInvariant(), scanResult, attachmentReferenceId));
    }

    public void RecordSourceStaged(Guid actorId, DateTimeOffset now)
    {
        RequireIdentifier(actorId, "Actor is required.");
        Require(Status is IngestionProposalStatus.Received or IngestionProposalStatus.ChangesRequested,
            "Sources cannot be changed after review begins.");
        Require(sources.Count > 0, "A source is required.");
        AppendRevision("source-staged", actorId, now);
    }

    public void AssignIdempotencyKey(string idempotencyKey)
    {
        RequireText(idempotencyKey, "Idempotency key is required.");
        Require(string.IsNullOrEmpty(IdempotencyKey) || IdempotencyKey == idempotencyKey,
            "Proposal idempotency key cannot be changed.");
        IdempotencyKey = idempotencyKey;
    }

    private void AppendRevision(string operation, Guid actorId, DateTimeOffset now)
    {
        RevisionNumber += 1;
        revisions.Add(new IngestionProposalRevision(Guid.NewGuid(),
            RevisionNumber,
            Status,
            operation,
            actorId,
            now,
            Manifest,
            Analysis,
            ReviewerComment,
            FailedLifecycleStatus,
            FailedProcessingStage,
            FailureErrorType,
            FailureMessage,
            IsRetryEligible));
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new DomainException(message);
        }
    }

    private static void RequireIdentifier(Guid value, string message) => Require(value != Guid.Empty, message);

    private static void RequireText(string value, string message) => Require(!string.IsNullOrWhiteSpace(value), message);

    private static void RequireSafeErrorType(string value)
    {
        Require(!string.IsNullOrWhiteSpace(value) && value.Length <= 64 && value.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'), "Failure type is invalid.");
    }

    private static void RequireSafeMessage(string value)
    {
        Require(!string.IsNullOrWhiteSpace(value) && value.Length <= 256 &&
            !value.Contains('\r') && !value.Contains('\n') &&
            !value.Contains("://", StringComparison.Ordinal) && !value.Contains('\\') && !value.Contains('/'),
            "Failure message is invalid.");
    }

    private static void RequireSafeSourceFileName(string value)
    {
        Require(value.Length <= 255 && !value.Contains('\r') && !value.Contains('\n') &&
            !value.Contains('\\') && !value.Contains('/') && !value.Contains("..", StringComparison.Ordinal) &&
            !value.Contains(':') && !Uri.TryCreate(value, UriKind.Absolute, out _),
            "Source filename must be a safe basename.");
    }

    private static void RequireStageMatchesLifecycle(IngestionProcessingStage processingStage, IngestionProposalStatus lifecycleStatus)
    {
        var valid = lifecycleStatus switch
        {
            IngestionProposalStatus.Received => processingStage == IngestionProcessingStage.Receive,
            IngestionProposalStatus.Analyzing => processingStage is IngestionProcessingStage.Scan or
                IngestionProcessingStage.Extract or IngestionProcessingStage.Normalize or
                IngestionProcessingStage.Retrieve or IngestionProcessingStage.Compare or
                IngestionProcessingStage.Compose,
            IngestionProposalStatus.Publishing => processingStage == IngestionProcessingStage.Publish,
            _ => false
        };
        Require(valid, "Processing stage is not valid for the proposal state.");
    }

    private IngestionProcessingStage StageForCurrentLifecycle() => Status switch
    {
        IngestionProposalStatus.Received => IngestionProcessingStage.Receive,
        IngestionProposalStatus.Analyzing => IngestionProcessingStage.Scan,
        IngestionProposalStatus.Publishing => IngestionProcessingStage.Publish,
        _ => throw new DomainException("Proposal is not in a processing stage.")
    };
}

public sealed record IngestionProposalRevision(
    Guid Id,
    long RevisionNumber,
    IngestionProposalStatus Status,
    string Operation,
    Guid ActorId,
    DateTimeOffset OccurredAt,
    string Manifest,
    string? Analysis,
    string? ReviewerComment,
    IngestionProposalStatus? FailedLifecycleStatus,
    IngestionProcessingStage? FailedProcessingStage,
    string? FailureErrorType,
    string? FailureMessage,
    bool IsRetryEligible);

/// <summary>Metadata-only reference to an externally stored source attachment.</summary>
public sealed record IngestionProposalSource(
    Guid Id,
    string FileName,
    string MimeType,
    long ByteSize,
    string DigestSha256,
    string ScanResult,
    Guid AttachmentReferenceId);

public sealed class DomainException(string message) : InvalidOperationException(message);

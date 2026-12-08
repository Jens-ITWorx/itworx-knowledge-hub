using System.Text.Json.Serialization;

namespace ItWorx.KnowledgeHub.Contracts.Ingestion;

public sealed record IngestionPublicationRequest(
    string Title,
    string Markdown,
    string DocumentType,
    string DocumentStatus,
    string MutationKind,
    Guid? ParentPageId = null,
    Guid? TargetPageId = null,
    string? ExpectedTargetETag = null);

public sealed record CreateIngestionProposalRequest(string Manifest, string? CorrelationId, IngestionPublicationRequest? Publication = null);
/// <summary>Human editors may send only Manifest/Rationale; the owning service
/// account may send only Analysis, which completes its analysis into ReadyForReview.</summary>
public sealed record PatchIngestionProposalRequest(string? Manifest, string? Rationale, string? Analysis = null);
public sealed record IngestionProposalDecisionRequest(string? Comment);
/// <summary>Bounded queue response. <c>ProjectId</c> and <c>Risk</c> are deliberately
/// nullable in the dossier until the separate intake processor persists those facts.</summary>
public sealed record IngestionProposalListResponse(
    IReadOnlyList<IngestionProposalSummary> Items,
    Guid? NextCursor,
    int Page = 1,
    int PageSize = 50,
    long Total = 0,
    string CorrelationId = "");
public sealed record IngestionProposalSummary(
    Guid Id,
    string CorrelationId,
    string Status,
    long RevisionNumber,
    int SourceCount,
    Guid SubmitterId = default,
    DateTimeOffset CreatedAt = default,
    IngestionProposalDestination? Destination = null,
    IngestionProposalMetadata? Metadata = null,
    string? MutationKind = null);
public sealed record IngestionProposalSourceDetail(Guid Id, string FileName, string MimeType, long ByteSize, string DigestSha256, string ScanResult, Guid AttachmentReferenceId);
public sealed record IngestionProposalRevisionDetail(long RevisionNumber, string Status, string Operation, Guid ActorId, DateTimeOffset OccurredAt);
public sealed record IngestionProposalDestination(Guid? PageId, Guid? ParentPageId, string? Title);
public sealed record IngestionProposalMetadata(string? DocumentType, string? DocumentStatus, Guid? ProjectId, string? Risk);
public sealed record IngestionProposalCitation(string Label, Guid? PageId, string? Excerpt, double? Confidence);
public sealed record IngestionProposalWarning(string Code, string Message, string? Severity);
public sealed record IngestionProposalCandidate(Guid? PageId, string? Title, string? Kind);
public sealed record IngestionProposalDiff(string? Before, string? After, string? Summary);
public sealed record IngestionProposalPermissions(bool CanEdit, bool CanDecide, bool CanPublish);
/// <summary>Complete metadata-only review/status dossier. It deliberately excludes
/// source bytes, storage paths, remote URLs, tokens, and secrets.</summary>
public sealed record IngestionProposalDetail(
    Guid Id, string CorrelationId, string Status, long RevisionNumber,
    string Manifest, string? Analysis, string? ReviewerComment,
    int RetryCount, int MaxPublishRetries, bool IsRetryEligible,
    string? FailedLifecycleStatus, string? FailedProcessingStage,
    string? FailureErrorType, string? FailureMessage,
    IReadOnlyList<IngestionProposalSourceDetail> Sources,
    IReadOnlyList<IngestionProposalRevisionDetail> Revisions,
    [property: JsonPropertyName("etag")] string ETag,
    Guid? PublishedPageId = null,
    long? PublishedPageRevisionNumber = null,
    Guid? SubmitterId = null,
    DateTimeOffset? CreatedAt = null,
    IngestionProposalDestination? Destination = null,
    IngestionProposalMetadata? Metadata = null,
    string? MutationKind = null,
    IReadOnlyList<IngestionProposalSourceDetail> Attachments = null!,
    string? ExpectedTargetETag = null,
    IReadOnlyList<IngestionProposalCitation> Citations = null!,
    IReadOnlyList<IngestionProposalWarning> Warnings = null!,
    IReadOnlyList<IngestionProposalCandidate> DuplicateCandidates = null!,
    IReadOnlyList<IngestionProposalCandidate> ConflictCandidates = null!,
    IngestionProposalDiff? Diff = null,
    IngestionProposalPermissions Permissions = null!);

public static class IngestionProblemTypes
{
    public const string FeatureDisabled = "https://itworx.local/problems/ingestion-feature-disabled";
    public const string ConcurrencyConflict = "https://itworx.local/problems/ingestion-concurrency-conflict";
    public const string NotFound = "https://itworx.local/problems/ingestion-proposal-not-found";
    public const string InvalidTransition = "https://itworx.local/problems/ingestion-invalid-transition";
    public const string StaleTarget = "https://itworx.local/problems/ingestion-target-stale";
}

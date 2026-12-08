namespace ItWorx.KnowledgeHub.Contracts.Errors;

/// <summary>
/// Stable, machine-readable RFC 7807 <c>type</c> URIs. Clients may branch on these
/// values; keep them append-only and never repurpose an existing one for a different
/// meaning (see docs/09-api-contract.md, "Every problem includes a stable
/// machine-readable type").
/// </summary>
public static class ProblemTypes
{
    private const string Prefix = "https://itworx.dev/problems/";

    public const string Validation = Prefix + "validation";
    public const string AuthenticationRequired = Prefix + "authentication-required";
    public const string Forbidden = Prefix + "forbidden";
    public const string NotFound = Prefix + "not-found";
    public const string ConcurrencyConflict = Prefix + "concurrency-conflict";
    public const string RateLimited = Prefix + "rate-limited";
    public const string SetupAlreadyCompleted = Prefix + "setup-already-completed";

    public const string InvalidCredentials = Prefix + "invalid-credentials";
    public const string AccountLockedOut = Prefix + "account-locked-out";
    public const string AccountDisabled = Prefix + "account-disabled";
    public const string InvalidRecoveryToken = Prefix + "invalid-recovery-token";
    public const string LastAdministrator = Prefix + "last-administrator";
    public const string CsrfValidationFailed = Prefix + "csrf-validation-failed";
    public const string PageNotFound = Prefix + "page-not-found";

    public const string PageManagedBySource = Prefix + "page-managed-by-source";
    public const string PageCycle = Prefix + "page-cycle";
    public const string PageTrashed = Prefix + "page-trashed";
    public const string TemplateNotFound = Prefix + "template-not-found";
    public const string DraftConflict = Prefix + "draft-conflict";
    public const string AttachmentNotFound = Prefix + "attachment-not-found";
    public const string AttachmentRejected = Prefix + "attachment-rejected";
    public const string AttachmentTooLarge = Prefix + "attachment-too-large";
    public const string ImportJobNotFound = Prefix + "import-job-not-found";
    public const string ImportSourceInvalid = Prefix + "import-source-invalid";
    public const string ImportNoApplicableAdapter = Prefix + "import-no-applicable-adapter";
    public const string ImportSourceChanged = Prefix + "import-source-changed";
    public const string ProjectNotFound = Prefix + "project-not-found";
    public const string ProjectInvalidTransition = Prefix + "project-invalid-transition";
    public const string DecisionNotFound = Prefix + "decision-not-found";
    public const string DecisionInvalidTransition = Prefix + "decision-invalid-transition";
    public const string RunbookNotFound = Prefix + "runbook-not-found";
    public const string ServiceAccountNotFound = Prefix + "service-account-not-found";
    public const string ServiceAccountTokenNotFound = Prefix + "service-account-token-not-found";
    public const string IdempotencyKeyConflict = Prefix + "idempotency-key-conflict";
    public const string StagingSessionNotFound = Prefix + "staging-session-not-found";
    public const string StagingSessionClosed = Prefix + "staging-session-closed";
    public const string ManualOverrideFieldNotAllowed = Prefix + "manual-override-field-not-allowed";
}

using ItWorx.KnowledgeHub.Application.Audit;

namespace ItWorx.KnowledgeHub.Application.Identity.UseCases;

public enum IssueRecoveryTokenStatus
{
    Success,
    UserNotFound
}

public sealed record IssueRecoveryTokenResult(
    IssueRecoveryTokenStatus Status,
    string? RawToken,
    DateTimeOffset? ExpiresAt);

/// <summary>Administrator-only: issues a single-use recovery token for another local
/// account, satisfying the "no email provider required" operator-issued recovery
/// journey (docs/12-auth-security.md).</summary>
public sealed class IssueRecoveryTokenUseCase(
    IUserAccountManager userAccounts,
    IRecoveryTokenService recoveryTokens,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<IssueRecoveryTokenResult> ExecuteAsync(
        Guid targetUserId,
        Guid issuedByUserId,
        string? correlationId,
        CancellationToken cancellationToken)
    {
        var account = await userAccounts.FindByIdAsync(targetUserId, cancellationToken);
        if (account is null)
        {
            return new IssueRecoveryTokenResult(IssueRecoveryTokenStatus.UserNotFound, null, null);
        }

        var issued = await recoveryTokens.IssueAsync(targetUserId, issuedByUserId, cancellationToken);

        // Deliberately never include the raw token in the audit summary.
        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                issuedByUserId,
                Source: "web",
                Action: "auth.recovery_token_issued",
                TargetType: "user",
                TargetId: targetUserId.ToString(),
                Summary: "Herstelcode uitgegeven door beheerder.",
                correlationId,
                timeProvider.GetUtcNow()),
            cancellationToken);

        return new IssueRecoveryTokenResult(
            IssueRecoveryTokenStatus.Success,
            issued.RawToken,
            issued.ExpiresAt);
    }
}

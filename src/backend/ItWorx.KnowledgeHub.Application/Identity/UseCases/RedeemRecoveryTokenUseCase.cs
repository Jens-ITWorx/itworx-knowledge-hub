using ItWorx.KnowledgeHub.Application.Audit;

namespace ItWorx.KnowledgeHub.Application.Identity.UseCases;

public enum RedeemRecoveryTokenStatus
{
    Success,
    InvalidOrExpiredToken,
    PasswordRejected
}

public sealed record RedeemRecoveryTokenResult(
    RedeemRecoveryTokenStatus Status,
    IReadOnlyList<string> Errors)
{
    public static readonly RedeemRecoveryTokenResult Success =
        new(RedeemRecoveryTokenStatus.Success, []);

    public static readonly RedeemRecoveryTokenResult InvalidOrExpiredToken =
        new(RedeemRecoveryTokenStatus.InvalidOrExpiredToken, []);

    public static RedeemRecoveryTokenResult PasswordRejected(IReadOnlyList<string> errors) =>
        new(RedeemRecoveryTokenStatus.PasswordRejected, errors);
}

public sealed class RedeemRecoveryTokenUseCase(
    IRecoveryTokenService recoveryTokens,
    IUserAccountManager userAccounts,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<RedeemRecoveryTokenResult> ExecuteAsync(
        string rawToken,
        string newPassword,
        string? correlationId,
        CancellationToken cancellationToken)
    {
        // The token is consumed atomically on lookup, before the new password is
        // validated. This is a deliberate trade-off: it prevents a single leaked/guessed
        // token from being replayed against multiple candidate passwords, at the cost of
        // requiring the operator to issue a fresh token if the first attempted password
        // is rejected.
        var userId = await recoveryTokens.RedeemAsync(rawToken, cancellationToken);
        if (userId is null)
        {
            return RedeemRecoveryTokenResult.InvalidOrExpiredToken;
        }

        var errors = await userAccounts.SetPasswordDirectAsync(userId.Value, newPassword, cancellationToken);
        if (errors.Count > 0)
        {
            return RedeemRecoveryTokenResult.PasswordRejected(errors);
        }

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                userId,
                Source: "web",
                Action: "auth.recovery_token_redeemed",
                TargetType: "user",
                TargetId: userId.Value.ToString(),
                Summary: "Wachtwoord hersteld via eenmalige herstelcode.",
                correlationId,
                timeProvider.GetUtcNow()),
            cancellationToken);

        return RedeemRecoveryTokenResult.Success;
    }
}

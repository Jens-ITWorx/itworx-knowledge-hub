using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Domain.Identity;

namespace ItWorx.KnowledgeHub.Application.Identity.UseCases;

public sealed record LoginCommand(string Email, string Password, string? CorrelationId);

public sealed class LoginUseCase(
    IUserAccountManager userAccounts,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<PasswordSignInOutcome> ExecuteAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        // An invalid email shape is treated identically to "invalid credentials" so the
        // response never confirms whether an account with that address exists.
        if (!EmailAddress.TryCreate(command.Email, out var email))
        {
            await RecordAsync(null, "auth.login_failed", "Ongeldige aanmeldpoging.", command.CorrelationId, now, cancellationToken);
            return PasswordSignInOutcome.InvalidCredentials;
        }

        var outcome = await userAccounts.PasswordSignInAsync(email!, command.Password, cancellationToken);

        var (action, summary) = outcome.Status switch
        {
            PasswordSignInStatus.Success => ("auth.login_succeeded", "Aanmelding geslaagd."),
            PasswordSignInStatus.LockedOut => ("auth.login_locked_out", "Account tijdelijk vergrendeld na herhaalde mislukte pogingen."),
            PasswordSignInStatus.AccountDisabled => ("auth.login_failed", "Aanmeldpoging voor uitgeschakeld account."),
            _ => ("auth.login_failed", "Ongeldige aanmeldpoging.")
        };

        await RecordAsync(outcome.Account?.Id, action, summary, command.CorrelationId, now, cancellationToken);
        return outcome;
    }

    private Task RecordAsync(
        Guid? userId,
        string action,
        string summary,
        string? correlationId,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        auditEvents.RecordAsync(
            new AuditEventRecord(
                userId is null ? AuditActorKind.System : AuditActorKind.User,
                userId,
                Source: "web",
                Action: action,
                TargetType: userId is null ? null : "user",
                TargetId: userId?.ToString(),
                Summary: summary,
                correlationId,
                now),
            cancellationToken);
}

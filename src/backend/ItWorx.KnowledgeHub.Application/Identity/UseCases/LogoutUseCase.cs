using ItWorx.KnowledgeHub.Application.Audit;

namespace ItWorx.KnowledgeHub.Application.Identity.UseCases;

public sealed class LogoutUseCase(
    IUserAccountManager userAccounts,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task ExecuteAsync(string? correlationId, CancellationToken cancellationToken)
    {
        var account = await userAccounts.GetSignedInAccountAsync(cancellationToken);
        await userAccounts.SignOutAsync(cancellationToken);

        if (account is not null)
        {
            await auditEvents.RecordAsync(
                new AuditEventRecord(
                    AuditActorKind.User,
                    account.Id,
                    Source: "web",
                    Action: "auth.logout",
                    TargetType: "user",
                    TargetId: account.Id.ToString(),
                    Summary: "Afgemeld.",
                    correlationId,
                    timeProvider.GetUtcNow()),
                cancellationToken);
        }
    }
}

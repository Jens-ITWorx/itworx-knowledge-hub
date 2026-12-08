using ItWorx.KnowledgeHub.Application.Audit;

namespace ItWorx.KnowledgeHub.Application.Automation.UseCases;

public sealed record RevokeServiceAccountTokenCommand(Guid TokenId, Guid ActorId, string? CorrelationId);

/// <summary>Revocation takes effect immediately for the very next request — tokens are
/// checked live against the database on every call, never cached as "valid" for the
/// lifetime of a process (docs/09-api-contract.md "can be revoked").</summary>
public sealed class RevokeServiceAccountTokenUseCase(
    IServiceAccountRepository serviceAccounts,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<bool> ExecuteAsync(RevokeServiceAccountTokenCommand command, CancellationToken cancellationToken)
    {
        var token = await serviceAccounts.FindTokenAsync(command.TokenId, cancellationToken);
        if (token is null)
        {
            return false;
        }

        var now = timeProvider.GetUtcNow();
        token.Revoke(now);
        await serviceAccounts.SaveChangesAsync(cancellationToken);

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User, command.ActorId, Source: "web", Action: "service_account.token_revoked",
                TargetType: "service_account_token", TargetId: token.Id.ToString(),
                Summary: "Service-accounttoken ingetrokken.", command.CorrelationId, now),
            cancellationToken);

        return true;
    }
}

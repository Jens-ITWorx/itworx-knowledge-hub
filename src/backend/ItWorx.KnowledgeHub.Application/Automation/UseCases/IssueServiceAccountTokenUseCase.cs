using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Domain.Automation;

namespace ItWorx.KnowledgeHub.Application.Automation.UseCases;

public sealed record IssueServiceAccountTokenCommand(
    Guid ServiceAccountId, IReadOnlyList<string> Scopes, Guid ActorId, string? CorrelationId);

public sealed record IssueServiceAccountTokenResult(Guid? TokenId, string? RawToken);

/// <summary>Adds a new token to an existing account — the rotation pattern is
/// "issue a new token, update the client, then revoke the old one" rather than an
/// in-place secret replacement, so a credential is never briefly unusable
/// (docs/09-api-contract.md "rotate").</summary>
public sealed class IssueServiceAccountTokenUseCase(
    IServiceAccountRepository serviceAccounts,
    IServiceAccountTokenIssuer tokenIssuer,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<IssueServiceAccountTokenResult> ExecuteAsync(IssueServiceAccountTokenCommand command, CancellationToken cancellationToken)
    {
        var account = await serviceAccounts.FindAsync(command.ServiceAccountId, cancellationToken);
        if (account is null)
        {
            return new IssueServiceAccountTokenResult(null, null);
        }

        var now = timeProvider.GetUtcNow();
        var issued = tokenIssuer.IssueNewToken();
        var token = ServiceAccountToken.Create(account.Id, issued.PublicId, issued.SecretHash, command.Scopes, expiresAt: null, now);

        serviceAccounts.AddToken(token);
        await serviceAccounts.SaveChangesAsync(cancellationToken);

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User, command.ActorId, Source: "web", Action: "service_account.token_issued",
                TargetType: "service_account", TargetId: account.Id.ToString(),
                Summary: $"Nieuw token uitgegeven voor service account '{account.Name}'.", command.CorrelationId, now),
            cancellationToken);

        return new IssueServiceAccountTokenResult(token.Id, issued.RawToken);
    }
}

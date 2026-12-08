using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Domain.Automation;

namespace ItWorx.KnowledgeHub.Application.Automation.UseCases;

public sealed record CreateServiceAccountCommand(
    Guid WorkspaceId, string Name, string Description, IReadOnlyList<string> Scopes, Guid ActorId, string? CorrelationId);

public sealed record CreateServiceAccountResult(Guid ServiceAccountId, Guid TokenId, string RawToken);

/// <summary>Creates a service account together with its first token, in one step —
/// there is no useful account without at least one credential. The raw token is
/// returned exactly once; it cannot be retrieved again after this call
/// (docs/09-api-contract.md: "The full token is shown once.").</summary>
public sealed class CreateServiceAccountUseCase(
    IServiceAccountRepository serviceAccounts,
    IServiceAccountTokenIssuer tokenIssuer,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<CreateServiceAccountResult> ExecuteAsync(CreateServiceAccountCommand command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var account = ServiceAccount.Create(command.WorkspaceId, command.Name, command.Description, command.ActorId, now);

        var issued = tokenIssuer.IssueNewToken();
        var token = ServiceAccountToken.Create(account.Id, issued.PublicId, issued.SecretHash, command.Scopes, expiresAt: null, now);

        serviceAccounts.Add(account);
        serviceAccounts.AddToken(token);
        await serviceAccounts.SaveChangesAsync(cancellationToken);

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User, command.ActorId, Source: "web", Action: "service_account.created",
                TargetType: "service_account", TargetId: account.Id.ToString(),
                Summary: $"Service account '{account.Name}' aangemaakt.", command.CorrelationId, now),
            cancellationToken);

        return new CreateServiceAccountResult(account.Id, token.Id, issued.RawToken);
    }
}

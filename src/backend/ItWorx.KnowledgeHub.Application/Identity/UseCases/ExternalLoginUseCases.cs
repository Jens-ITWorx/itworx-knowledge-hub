using ItWorx.KnowledgeHub.Application.Audit;

namespace ItWorx.KnowledgeHub.Application.Identity.UseCases;

public enum ExternalSignInResult
{
    Success,
    NotLinked,
    Refused,
    Failed
}

/// <summary>
/// Completes a sign-in through an external provider (ADR-043). Only an existing,
/// explicitly linked, enabled local account can be signed in; nothing is provisioned.
/// </summary>
public sealed class CompleteExternalSignInUseCase(
    IExternalLoginManager externalLogins,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<ExternalSignInResult> ExecuteAsync(string? correlationId, CancellationToken cancellationToken)
    {
        var identity = await externalLogins.ReadExternalIdentityAsync(linkingUserId: null, cancellationToken);
        if (identity is null)
        {
            await externalLogins.ClearExternalIdentityAsync(cancellationToken);
            await RecordAsync(null, "auth.login_failed", "Externe aanmelding zonder geldige identiteit.", correlationId, cancellationToken);
            return ExternalSignInResult.Failed;
        }

        var outcome = await externalLogins.SignInAsync(identity, cancellationToken);
        if (outcome.Status != ExternalSignInStatus.Success)
        {
            await externalLogins.ClearExternalIdentityAsync(cancellationToken);
        }

        switch (outcome.Status)
        {
            case ExternalSignInStatus.Success:
                await RecordAsync(outcome.UserId, "auth.login_succeeded", $"Aanmelding via {identity.ProviderDisplayName} geslaagd.", correlationId, cancellationToken);
                return ExternalSignInResult.Success;
            case ExternalSignInStatus.LockedOut:
                await RecordAsync(outcome.UserId, "auth.login_locked_out", $"Aanmelding via {identity.ProviderDisplayName} geweigerd: account tijdelijk vergrendeld.", correlationId, cancellationToken);
                return ExternalSignInResult.Refused;
            case ExternalSignInStatus.AccountDisabled:
                await RecordAsync(outcome.UserId, "auth.login_failed", $"Aanmelding via {identity.ProviderDisplayName} voor uitgeschakeld account.", correlationId, cancellationToken);
                return ExternalSignInResult.Refused;
            default:
                await RecordAsync(null, "auth.login_failed", $"Aanmelding via {identity.ProviderDisplayName} zonder gekoppeld account.", correlationId, cancellationToken);
                return ExternalSignInResult.NotLinked;
        }
    }

    private Task RecordAsync(Guid? userId, string action, string summary, string? correlationId, CancellationToken cancellationToken) =>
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
                timeProvider.GetUtcNow()),
            cancellationToken);
}

/// <summary>Links the provider identity from the current round trip to the signed-in
/// local user who started it.</summary>
public sealed class LinkExternalLoginUseCase(
    IExternalLoginManager externalLogins,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    /// <returns><see langword="null"/> when the round trip did not belong to this user
    /// or carried no identity.</returns>
    public async Task<ExternalLinkStatus?> ExecuteAsync(Guid userId, string? correlationId, CancellationToken cancellationToken)
    {
        var identity = await externalLogins.ReadExternalIdentityAsync(userId, cancellationToken);
        await externalLogins.ClearExternalIdentityAsync(cancellationToken);
        if (identity is null)
        {
            return null;
        }

        var status = await externalLogins.LinkAsync(userId, identity, cancellationToken);
        var (action, summary) = status switch
        {
            ExternalLinkStatus.Linked => ("auth.external_login_linked", $"Aanmelding via {identity.ProviderDisplayName} gekoppeld."),
            ExternalLinkStatus.AlreadyLinked => ((string?)null, (string?)null),
            ExternalLinkStatus.LinkedToAnotherAccount => ("auth.external_login_link_refused", $"Koppeling met {identity.ProviderDisplayName} geweigerd: identiteit hoort bij een ander account."),
            ExternalLinkStatus.ProviderAlreadyLinked => ("auth.external_login_link_refused", $"Koppeling met {identity.ProviderDisplayName} geweigerd: er is al een andere identiteit gekoppeld."),
            _ => ((string?)null, (string?)null)
        };

        if (action is not null)
        {
            await auditEvents.RecordAsync(
                new AuditEventRecord(
                    AuditActorKind.User,
                    userId,
                    Source: "web",
                    Action: action,
                    TargetType: "user",
                    TargetId: userId.ToString(),
                    Summary: summary!,
                    correlationId,
                    timeProvider.GetUtcNow()),
                cancellationToken);
        }

        return status;
    }
}

public sealed class UnlinkExternalLoginUseCase(
    IExternalLoginManager externalLogins,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<bool> ExecuteAsync(Guid userId, string provider, string providerDisplayName, string? correlationId, CancellationToken cancellationToken)
    {
        if (!await externalLogins.UnlinkAsync(userId, provider, cancellationToken))
        {
            return false;
        }

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                userId,
                Source: "web",
                Action: "auth.external_login_unlinked",
                TargetType: "user",
                TargetId: userId.ToString(),
                Summary: $"Koppeling met {providerDisplayName} verwijderd.",
                correlationId,
                timeProvider.GetUtcNow()),
            cancellationToken);
        return true;
    }
}

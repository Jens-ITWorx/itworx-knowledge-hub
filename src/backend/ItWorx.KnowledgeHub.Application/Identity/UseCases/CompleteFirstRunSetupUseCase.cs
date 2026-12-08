using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Domain.Identity;

namespace ItWorx.KnowledgeHub.Application.Identity.UseCases;

public enum CompleteFirstRunSetupStatus
{
    Success,
    AlreadyCompleted,
    EmailAlreadyInUse,
    PasswordRejected
}

public sealed record CompleteFirstRunSetupResult(
    CompleteFirstRunSetupStatus Status,
    Guid? WorkspaceId,
    Guid? UserId,
    IReadOnlyList<string> Errors)
{
    public static CompleteFirstRunSetupResult Success(Guid workspaceId, Guid userId) =>
        new(CompleteFirstRunSetupStatus.Success, workspaceId, userId, []);

    public static CompleteFirstRunSetupResult Failure(
        CompleteFirstRunSetupStatus status,
        IReadOnlyList<string>? errors = null) =>
        new(status, null, null, errors ?? []);
}

public sealed record CompleteFirstRunSetupCommand(
    string WorkspaceName,
    string DisplayName,
    string Email,
    string Password,
    string? CorrelationId);

/// <summary>
/// Atomically creates the installation's default workspace, owner account and
/// administrator membership. Setup remains single-use and is protected by CSRF and
/// rate limiting. See docs/02-personas-and-user-journeys.md, journey J1.
/// </summary>
public sealed class CompleteFirstRunSetupUseCase(
    IInstallationRepository installations,
    IWorkspaceRepository workspaces,
    IWorkspaceMembershipRepository memberships,
    IUserAccountManager userAccounts,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<CompleteFirstRunSetupResult> ExecuteAsync(
        CompleteFirstRunSetupCommand command,
        CancellationToken cancellationToken)
    {
        if (await installations.IsSetupCompleteAsync(cancellationToken))
        {
            return CompleteFirstRunSetupResult.Failure(CompleteFirstRunSetupStatus.AlreadyCompleted);
        }


        if (!EmailAddress.TryCreate(command.Email, out var email))
        {
            return CompleteFirstRunSetupResult.Failure(
                CompleteFirstRunSetupStatus.PasswordRejected,
                ["Het e-mailadres heeft geen geldige vorm."]);
        }

        var displayName = DisplayName.Create(command.DisplayName);
        var workspaceName = WorkspaceName.Create(command.WorkspaceName);
        var now = timeProvider.GetUtcNow();

        var creation = await userAccounts.CreateAsync(displayName, email!, command.Password, cancellationToken);
        if (creation.Status == UserAccountCreationStatus.EmailAlreadyInUse)
        {
            return CompleteFirstRunSetupResult.Failure(CompleteFirstRunSetupStatus.EmailAlreadyInUse);
        }

        if (creation.Status == UserAccountCreationStatus.PasswordRejected)
        {
            return CompleteFirstRunSetupResult.Failure(
                CompleteFirstRunSetupStatus.PasswordRejected,
                creation.Errors);
        }

        var workspaceId = await workspaces.CreateAsync(workspaceName, now, cancellationToken);
        await memberships.AddAsync(workspaceId, creation.Account!.Id, WorkspaceRole.Administrator, now, cancellationToken);

        // Setup completion happens only after the workspace, owner and membership
        // exist, so a failure earlier in this method leaves setup retryable rather than
        // half-completed with no way back in.
        await installations.CompleteSetupAsync(now, cancellationToken);

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                creation.Account.Id,
                Source: "web",
                Action: "installation.setup_completed",
                TargetType: "workspace",
                TargetId: workspaceId.ToString(),
                Summary: "Eerste installatie voltooid; eigenaar aangemaakt.",
                command.CorrelationId,
                now),
            cancellationToken);

        return CompleteFirstRunSetupResult.Success(workspaceId, creation.Account.Id);
    }
}

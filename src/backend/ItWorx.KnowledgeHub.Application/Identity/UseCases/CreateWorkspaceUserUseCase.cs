using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Domain.Identity;

namespace ItWorx.KnowledgeHub.Application.Identity.UseCases;

public enum CreateWorkspaceUserStatus
{
    Success,
    EmailAlreadyInUse,
    PasswordRejected,
    ValidationFailed,
    WorkspaceNotFound
}

public sealed record CreateWorkspaceUserResult(
    CreateWorkspaceUserStatus Status,
    UserAccount? Account,
    WorkspaceRole? Role,
    IReadOnlyList<string> Errors)
{
    public static CreateWorkspaceUserResult Success(UserAccount account, WorkspaceRole role) =>
        new(CreateWorkspaceUserStatus.Success, account, role, []);

    public static CreateWorkspaceUserResult Failure(
        CreateWorkspaceUserStatus status,
        IReadOnlyList<string>? errors = null) =>
        new(status, null, null, errors ?? []);
}

/// <summary>Administrator-only onboarding of another local account. There is no invite
/// email; the administrator sets an initial password and communicates it out of band,
/// consistent with the "no email provider required" design (docs/12-auth-security.md).
/// </summary>
public sealed class CreateWorkspaceUserUseCase(
    IWorkspaceRepository workspaces,
    IWorkspaceMembershipRepository memberships,
    IUserAccountManager userAccounts,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<CreateWorkspaceUserResult> ExecuteAsync(
        string displayName,
        string email,
        string password,
        string role,
        Guid createdByUserId,
        string? correlationId,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<WorkspaceRole>(role, ignoreCase: true, out var parsedRole))
        {
            return CreateWorkspaceUserResult.Failure(
                CreateWorkspaceUserStatus.ValidationFailed,
                ["Onbekende rol."]);
        }

        if (!EmailAddress.TryCreate(email, out var emailAddress))
        {
            return CreateWorkspaceUserResult.Failure(
                CreateWorkspaceUserStatus.ValidationFailed,
                ["Het e-mailadres heeft geen geldige vorm."]);
        }

        DisplayName parsedDisplayName;
        try
        {
            parsedDisplayName = DisplayName.Create(displayName);
        }
        catch (ArgumentException ex)
        {
            return CreateWorkspaceUserResult.Failure(CreateWorkspaceUserStatus.ValidationFailed, [ex.Message]);
        }

        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return CreateWorkspaceUserResult.Failure(CreateWorkspaceUserStatus.WorkspaceNotFound);
        }

        var creation = await userAccounts.CreateAsync(parsedDisplayName, emailAddress!, password, cancellationToken);
        if (creation.Status == UserAccountCreationStatus.EmailAlreadyInUse)
        {
            return CreateWorkspaceUserResult.Failure(CreateWorkspaceUserStatus.EmailAlreadyInUse);
        }

        if (creation.Status == UserAccountCreationStatus.PasswordRejected)
        {
            return CreateWorkspaceUserResult.Failure(CreateWorkspaceUserStatus.PasswordRejected, creation.Errors);
        }

        var now = timeProvider.GetUtcNow();
        await memberships.AddAsync(workspaceId.Value, creation.Account!.Id, parsedRole, now, cancellationToken);

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                createdByUserId,
                Source: "web",
                Action: "user.created",
                TargetType: "user",
                TargetId: creation.Account.Id.ToString(),
                Summary: $"Gebruiker aangemaakt met rol {parsedRole}.",
                correlationId,
                now),
            cancellationToken);

        return CreateWorkspaceUserResult.Success(creation.Account, parsedRole);
    }
}

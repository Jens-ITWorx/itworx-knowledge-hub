using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Domain.Identity;

namespace ItWorx.KnowledgeHub.Application.Identity.UseCases;

public enum UpdateWorkspaceUserStatus
{
    Success,
    UserNotFound,
    ValidationFailed,
    WouldRemoveLastAdministrator
}

public sealed record UpdateWorkspaceUserResult(UpdateWorkspaceUserStatus Status, IReadOnlyList<string> Errors)
{
    public static readonly UpdateWorkspaceUserResult Success = new(UpdateWorkspaceUserStatus.Success, []);

    public static UpdateWorkspaceUserResult Failure(UpdateWorkspaceUserStatus status, IReadOnlyList<string>? errors = null) =>
        new(status, errors ?? []);
}

/// <summary>Changes a member's role and/or enabled state. Enforces the "at least one
/// enabled administrator" invariant (docs/07-domain-model.md) before applying either
/// change, since both can remove the last enabled administrator.</summary>
public sealed class UpdateWorkspaceUserUseCase(
    IWorkspaceRepository workspaces,
    IWorkspaceMembershipRepository memberships,
    IUserAccountManager userAccounts,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<UpdateWorkspaceUserResult> ExecuteAsync(
        Guid targetUserId,
        string? role,
        bool? enabled,
        Guid updatedByUserId,
        string? correlationId,
        CancellationToken cancellationToken)
    {
        WorkspaceRole? parsedRole = null;
        if (role is not null)
        {
            if (!Enum.TryParse<WorkspaceRole>(role, ignoreCase: true, out var value))
            {
                return UpdateWorkspaceUserResult.Failure(
                    UpdateWorkspaceUserStatus.ValidationFailed,
                    ["Onbekende rol."]);
            }

            parsedRole = value;
        }

        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        var account = await userAccounts.FindByIdAsync(targetUserId, cancellationToken);
        var currentRole = workspaceId is null
            ? null
            : await memberships.GetRoleAsync(workspaceId.Value, targetUserId, cancellationToken);

        if (workspaceId is null || account is null || currentRole is null)
        {
            return UpdateWorkspaceUserResult.Failure(UpdateWorkspaceUserStatus.UserNotFound);
        }

        var willStayAdministrator = (parsedRole ?? currentRole.Value) == WorkspaceRole.Administrator;
        var willStayEnabled = enabled ?? account.Enabled;
        var losesAdministratorCoverage =
            currentRole.Value == WorkspaceRole.Administrator
            && account.Enabled
            && !(willStayAdministrator && willStayEnabled);

        if (losesAdministratorCoverage)
        {
            var remainingEnabledAdministrators = await CountOtherEnabledAdministratorsAsync(
                workspaceId.Value,
                excludingUserId: targetUserId,
                cancellationToken);

            if (remainingEnabledAdministrators == 0)
            {
                return UpdateWorkspaceUserResult.Failure(UpdateWorkspaceUserStatus.WouldRemoveLastAdministrator);
            }
        }

        var now = timeProvider.GetUtcNow();

        if (parsedRole is not null && parsedRole.Value != currentRole.Value)
        {
            await memberships.ChangeRoleAsync(workspaceId.Value, targetUserId, parsedRole.Value, now, cancellationToken);
        }

        if (enabled is not null && enabled.Value != account.Enabled)
        {
            await userAccounts.SetEnabledAsync(targetUserId, enabled.Value, cancellationToken);
        }

        await auditEvents.RecordAsync(
            new AuditEventRecord(
                AuditActorKind.User,
                updatedByUserId,
                Source: "web",
                Action: "user.updated",
                TargetType: "user",
                TargetId: targetUserId.ToString(),
                Summary: "Gebruikersrol/-status bijgewerkt door beheerder.",
                correlationId,
                now),
            cancellationToken);

        return UpdateWorkspaceUserResult.Success;
    }

    private async Task<int> CountOtherEnabledAdministratorsAsync(
        Guid workspaceId,
        Guid excludingUserId,
        CancellationToken cancellationToken)
    {
        var membershipList = await memberships.ListAsync(workspaceId, cancellationToken);
        var administratorIds = membershipList
            .Where(membership => membership.Role == WorkspaceRole.Administrator && membership.UserId != excludingUserId)
            .Select(membership => membership.UserId)
            .ToList();

        var count = 0;
        foreach (var administratorId in administratorIds)
        {
            var administratorAccount = await userAccounts.FindByIdAsync(administratorId, cancellationToken);
            if (administratorAccount is { Enabled: true })
            {
                count++;
            }
        }

        return count;
    }
}

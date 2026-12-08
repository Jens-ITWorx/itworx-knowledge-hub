using ItWorx.KnowledgeHub.Application.Identity;
using Microsoft.AspNetCore.Authorization;

namespace ItWorx.KnowledgeHub.Api.Authorization;

/// <summary>
/// Resolves the caller's role from the database on every check — not from a role claim
/// baked into the sign-in cookie — so a role change or account disablement takes effect
/// immediately rather than only after the user's next sign-in.
/// </summary>
public sealed class WorkspaceRoleAuthorizationHandler(
    IUserAccountManager userAccounts,
    IWorkspaceRepository workspaces,
    IWorkspaceMembershipRepository memberships)
    : AuthorizationHandler<WorkspaceRoleRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        WorkspaceRoleRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var account = await userAccounts.GetSignedInAccountAsync(CancellationToken.None);
        if (account is null || !account.Enabled)
        {
            return;
        }

        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(CancellationToken.None);
        if (workspaceId is null)
        {
            return;
        }

        var role = await memberships.GetRoleAsync(workspaceId.Value, account.Id, CancellationToken.None);
        if (role is not null && role.Value >= requirement.MinimumRole)
        {
            context.Succeed(requirement);
        }
    }
}

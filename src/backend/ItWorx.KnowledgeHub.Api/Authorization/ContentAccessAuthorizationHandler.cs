using ItWorx.KnowledgeHub.Application.Identity;
using Microsoft.AspNetCore.Authorization;

namespace ItWorx.KnowledgeHub.Api.Authorization;

/// <summary>
/// Two independent success paths, checked in order — a service-token claim never needs
/// a database round trip for the common case, and a cookie-authenticated human is
/// resolved live from the database exactly as <c>WorkspaceRoleAuthorizationHandler</c>
/// already does (never from a stale role claim baked into the cookie).
/// </summary>
public sealed class ContentAccessAuthorizationHandler(
    IUserAccountManager userAccounts,
    IWorkspaceRepository workspaces,
    IWorkspaceMembershipRepository memberships)
    : AuthorizationHandler<ContentAccessRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, ContentAccessRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        if (context.User.HasClaim(ServiceTokenAuthenticationHandler.ScopeClaimType, requirement.RequiredScope))
        {
            context.Succeed(requirement);
            return;
        }

        // A service-token principal that lacks the required scope must not fall
        // through to the human/cookie path below — GetSignedInAccountAsync would
        // legitimately return null for it anyway, but failing fast here keeps the two
        // paths clearly separated.
        if (context.User.HasClaim(claim => claim.Type == ServiceTokenAuthenticationHandler.ServiceAccountClaimType))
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

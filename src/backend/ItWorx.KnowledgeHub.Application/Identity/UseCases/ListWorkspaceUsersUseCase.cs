using ItWorx.KnowledgeHub.Domain.Identity;

namespace ItWorx.KnowledgeHub.Application.Identity.UseCases;

public sealed record WorkspaceUserSummary(UserAccount Account, WorkspaceRole Role);

public sealed class ListWorkspaceUsersUseCase(
    IWorkspaceRepository workspaces,
    IWorkspaceMembershipRepository memberships,
    IUserAccountManager userAccounts)
{
    public async Task<IReadOnlyList<WorkspaceUserSummary>> ExecuteAsync(CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return [];
        }

        var membershipList = await memberships.ListAsync(workspaceId.Value, cancellationToken);
        var accounts = await userAccounts.ListAsync(cancellationToken);
        var accountsById = accounts.ToDictionary(account => account.Id);

        var result = new List<WorkspaceUserSummary>(membershipList.Count);
        foreach (var membership in membershipList)
        {
            if (accountsById.TryGetValue(membership.UserId, out var account))
            {
                result.Add(new WorkspaceUserSummary(account, membership.Role));
            }
        }

        return result
            .OrderBy(summary => summary.Account.DisplayName, StringComparer.Ordinal)
            .ToList();
    }
}

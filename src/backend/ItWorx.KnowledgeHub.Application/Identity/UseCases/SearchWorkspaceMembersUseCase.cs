namespace ItWorx.KnowledgeHub.Application.Identity.UseCases;

public sealed record WorkspaceMemberSearchResult(Guid Id, string DisplayName, string Email);

/// <summary>
/// Backs the accessible owner picker (docs/adr/ADR-029-v2-r5-final-hardening.md,
/// brief Phase 7) — replaces manual `OwnerId`/GUID entry in editorial-profile and
/// project forms. Deliberately narrower than <c>ListWorkspaceUsersUseCase</c> (the
/// Administrator-only `GET /admin/users`): only enabled members of the current
/// workspace, only the three fields a picker needs, and reachable by any Reader —
/// never a way to enumerate accounts outside the workspace or disabled accounts.
/// </summary>
public sealed class SearchWorkspaceMembersUseCase(
    IWorkspaceRepository workspaces, IWorkspaceMembershipRepository memberships, IUserAccountManager userAccounts)
{
    private const int MaxResults = 25;

    public async Task<IReadOnlyList<WorkspaceMemberSearchResult>> ExecuteAsync(
        string? query, CancellationToken cancellationToken)
    {
        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return [];
        }

        var membershipList = await memberships.ListAsync(workspaceId.Value, cancellationToken);
        if (membershipList.Count == 0)
        {
            return [];
        }

        var accounts = await userAccounts.ListAsync(cancellationToken);
        var accountsById = accounts.ToDictionary(account => account.Id);

        IEnumerable<UserAccount> candidates = membershipList
            .Select(membership => accountsById.GetValueOrDefault(membership.UserId))
            .Where(account => account is not null && account.Enabled)!;

        var trimmedQuery = query?.Trim();
        if (!string.IsNullOrEmpty(trimmedQuery))
        {
            candidates = candidates.Where(account =>
                account.DisplayName.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase)
                || account.Email.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase));
        }

        return candidates
            .OrderBy(account => account.DisplayName, StringComparer.Ordinal)
            .Take(MaxResults)
            .Select(account => new WorkspaceMemberSearchResult(account.Id, account.DisplayName, account.Email))
            .ToList();
    }
}

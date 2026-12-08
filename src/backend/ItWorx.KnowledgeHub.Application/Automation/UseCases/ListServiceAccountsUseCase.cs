using ItWorx.KnowledgeHub.Domain.Automation;

namespace ItWorx.KnowledgeHub.Application.Automation.UseCases;

public sealed record ServiceAccountView(ServiceAccount Account, IReadOnlyList<ServiceAccountToken> Tokens);

public sealed class ListServiceAccountsUseCase(IServiceAccountRepository serviceAccounts)
{
    public async Task<IReadOnlyList<ServiceAccountView>> ExecuteAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var accounts = await serviceAccounts.ListAsync(workspaceId, cancellationToken);
        var views = new List<ServiceAccountView>(accounts.Count);
        foreach (var account in accounts)
        {
            var tokens = await serviceAccounts.GetTokensAsync(account.Id, cancellationToken);
            views.Add(new ServiceAccountView(account, tokens));
        }

        return views;
    }
}

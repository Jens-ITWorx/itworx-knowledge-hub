using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;

namespace ItWorx.KnowledgeHub.Infrastructure.Identity;

/// <summary>
/// Repurposes ASP.NET Core Identity's "confirmed account" gate (normally used for email
/// confirmation, which this product does not use) to block sign-in for accounts an
/// administrator has disabled, via <c>IdentityOptions.SignIn.RequireConfirmedAccount</c>.
/// </summary>
public sealed class EnabledAccountConfirmation : IUserConfirmation<ApplicationUser>
{
    public Task<bool> IsConfirmedAsync(UserManager<ApplicationUser> manager, ApplicationUser user) =>
        Task.FromResult(user.Enabled);
}

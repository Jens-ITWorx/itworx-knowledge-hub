using System.Security.Claims;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Identity;

/// <summary>
/// ASP.NET Core Identity implementation of <see cref="IExternalLoginManager"/> on the
/// existing <c>user_logins</c> table (ADR-043).
/// </summary>
public sealed class ExternalLoginManager(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    KnowledgeHubDbContext dbContext,
    IHttpContextAccessor httpContextAccessor,
    ExternalLoginSettings settings,
    TimeProvider timeProvider) : IExternalLoginManager
{
    /// <summary>Authentication-properties key Identity uses for the linking user.</summary>
    private const string XsrfKey = "XsrfId";

    private const string LoginProviderKey = "LoginProvider";

    public async Task<ExternalIdentity?> ReadExternalIdentityAsync(Guid? linkingUserId, CancellationToken cancellationToken)
    {
        var httpContext = httpContextAccessor.HttpContext;
        if (httpContext is null)
        {
            return null;
        }

        var result = await httpContext.AuthenticateAsync(IdentityConstants.ExternalScheme);
        var items = result.Properties?.Items;
        if (!result.Succeeded || result.Principal is null || items is null
            || !items.TryGetValue(LoginProviderKey, out var provider)
            || provider != ExternalLoginSettings.OidcProvider)
        {
            return null;
        }

        items.TryGetValue(XsrfKey, out var startedFor);
        if (linkingUserId is { } expected
            && !string.Equals(startedFor, expected.ToString(), StringComparison.Ordinal))
        {
            return null;
        }

        // A round trip started for linking can never sign anybody in.
        if (linkingUserId is null && startedFor is not null)
        {
            return null;
        }

        var subject = result.Principal.FindFirstValue("sub")
            ?? result.Principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(subject))
        {
            return null;
        }

        return new ExternalIdentity(provider, subject, settings.DisplayName);
    }

    public async Task<ExternalSignInOutcome> SignInAsync(ExternalIdentity identity, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByLoginAsync(identity.Provider, identity.ProviderKey);
        if (user is null)
        {
            return new ExternalSignInOutcome(ExternalSignInStatus.NotLinked, null);
        }

        var result = await signInManager.ExternalLoginSignInAsync(
            identity.Provider,
            identity.ProviderKey,
            isPersistent: true,
            bypassTwoFactor: true);

        if (result.Succeeded)
        {
            await RecordLastLoginBestEffortAsync(user);
            return new ExternalSignInOutcome(ExternalSignInStatus.Success, user.Id);
        }

        if (result.IsLockedOut)
        {
            return new ExternalSignInOutcome(ExternalSignInStatus.LockedOut, user.Id);
        }

        return new ExternalSignInOutcome(
            result.IsNotAllowed ? ExternalSignInStatus.AccountDisabled : ExternalSignInStatus.NotLinked,
            user.Id);
    }

    public async Task<ExternalLinkStatus> LinkAsync(Guid userId, ExternalIdentity identity, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.Enabled)
        {
            return ExternalLinkStatus.UnknownUser;
        }

        var owner = await userManager.FindByLoginAsync(identity.Provider, identity.ProviderKey);
        if (owner is not null)
        {
            return owner.Id == user.Id ? ExternalLinkStatus.AlreadyLinked : ExternalLinkStatus.LinkedToAnotherAccount;
        }

        var existing = await userManager.GetLoginsAsync(user);
        if (existing.Any(login => login.LoginProvider == identity.Provider))
        {
            return ExternalLinkStatus.ProviderAlreadyLinked;
        }

        try
        {
            var added = await userManager.AddLoginAsync(
                user,
                new UserLoginInfo(identity.Provider, identity.ProviderKey, identity.ProviderDisplayName));
            if (added.Succeeded)
            {
                return ExternalLinkStatus.Linked;
            }
        }
        catch (DbUpdateException)
        {
            // The primary key on (login_provider, provider_key) lost a race with a
            // concurrent link of the same identity.
        }

        dbContext.ChangeTracker.Clear();
        owner = await userManager.FindByLoginAsync(identity.Provider, identity.ProviderKey);
        return owner?.Id == userId ? ExternalLinkStatus.AlreadyLinked : ExternalLinkStatus.LinkedToAnotherAccount;
    }

    public async Task<bool> UnlinkAsync(Guid userId, string provider, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return false;
        }

        var login = (await userManager.GetLoginsAsync(user)).FirstOrDefault(item => item.LoginProvider == provider);
        if (login is null)
        {
            return false;
        }

        var removed = await userManager.RemoveLoginAsync(user, login.LoginProvider, login.ProviderKey);
        if (!removed.Succeeded)
        {
            return false;
        }

        // RemoveLoginAsync rotates the security stamp, which ends every session of this
        // user. Re-issue the current one so the person who unlinked stays signed in.
        await signInManager.RefreshSignInAsync(user);
        return true;
    }

    public async Task<IReadOnlyList<ExternalLoginLink>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return [];
        }

        return (await userManager.GetLoginsAsync(user))
            .Select(login => new ExternalLoginLink(login.LoginProvider, login.ProviderDisplayName ?? login.LoginProvider))
            .ToList();
    }

    public async Task ClearExternalIdentityAsync(CancellationToken cancellationToken)
    {
        var httpContext = httpContextAccessor.HttpContext;
        if (httpContext is not null)
        {
            await httpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        }
    }

    /// <summary>Same best-effort bookkeeping as password sign-in: a lost concurrency
    /// race on the user row never turns a successful sign-in into an error.</summary>
    private async Task RecordLastLoginBestEffortAsync(ApplicationUser user)
    {
        var now = timeProvider.GetUtcNow();
        user.LastLoginAt = now;
        user.UpdatedAt = now;
        try
        {
            if (!(await userManager.UpdateAsync(user)).Succeeded)
            {
                await dbContext.Entry(user).ReloadAsync();
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            await dbContext.Entry(user).ReloadAsync();
        }
    }
}

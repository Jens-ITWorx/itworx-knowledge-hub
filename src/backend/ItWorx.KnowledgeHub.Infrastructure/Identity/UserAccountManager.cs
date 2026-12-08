using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Identity;

/// <summary>
/// Implements the Application-facing account/sign-in port on top of ASP.NET Core
/// Identity's <see cref="UserManager{TUser}"/> and <see cref="SignInManager{TUser}"/>,
/// so password hashing, lockout and cookie sign-in stay on a reviewed implementation
/// (see docs/12-auth-security.md).
/// </summary>
public sealed class UserAccountManager(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    KnowledgeHubDbContext dbContext,
    IHttpContextAccessor httpContextAccessor,
    TimeProvider timeProvider) : IUserAccountManager
{
    public async Task<UserAccountCreationResult> CreateAsync(
        DisplayName displayName,
        EmailAddress email,
        string password,
        CancellationToken cancellationToken)
    {
        var existing = await userManager.FindByEmailAsync(email.Value);
        if (existing is not null)
        {
            return UserAccountCreationResult.EmailAlreadyInUse();
        }

        var now = timeProvider.GetUtcNow();
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email.Value,
            Email = email.Value,
            DisplayName = displayName.Value,
            Enabled = true,
            CreatedAt = now,
            UpdatedAt = now
        };

        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            return UserAccountCreationResult.PasswordRejected(TranslateErrors(result.Errors));
        }

        return UserAccountCreationResult.Success(ToUserAccount(user));
    }

    public async Task<PasswordSignInOutcome> PasswordSignInAsync(
        EmailAddress email,
        string password,
        CancellationToken cancellationToken)
    {
        // SignInManager.PasswordSignInAsync (and RecordLastLoginBestEffortAsync below)
        // each perform their own bookkeeping updates to the user row — resetting the
        // failed-access counter, recording the last-login time — using Identity's
        // optimistic-concurrency ConcurrencyStamp, via the one DbContext for this
        // request. Two genuinely concurrent sign-in attempts for the same account (e.g.
        // two browser tabs) can race on that token at any one of these points and
        // surface as a DbUpdateConcurrencyException, even though the credentials
        // themselves were correct. A partial recovery at just the failing call site is
        // not enough: a failed SaveChanges leaves its entities tracked as "Modified"
        // with a now-stale token, which then poisons the *next* unrelated SaveChanges
        // on this same request's DbContext (including, e.g., writing this login's audit
        // event afterwards). So on any such race, clear the whole change tracker and
        // retry the entire sign-in attempt once, from a fresh read — the standard,
        // safe response to a lost optimistic-concurrency conflict.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var user = await userManager.FindByEmailAsync(email.Value);
            if (user is null)
            {
                // Run a password hash so that "no such account" takes approximately the
                // same amount of time as "wrong password" for an existing account, and
                // the response is identical either way.
                userManager.PasswordHasher.HashPassword(null!, "no-account-timing-guard");
                return PasswordSignInOutcome.InvalidCredentials;
            }

            try
            {
                var result = await signInManager.PasswordSignInAsync(
                    user,
                    password,
                    isPersistent: true,
                    lockoutOnFailure: true);

                if (result.Succeeded)
                {
                    await RecordLastLoginBestEffortAsync(user);
                    return PasswordSignInOutcome.Success(ToUserAccount(user));
                }

                if (result.IsLockedOut)
                {
                    return PasswordSignInOutcome.LockedOut;
                }

                if (result.IsNotAllowed)
                {
                    return PasswordSignInOutcome.AccountDisabled;
                }

                return PasswordSignInOutcome.InvalidCredentials;
            }
            catch (DbUpdateConcurrencyException) when (attempt == 0)
            {
                dbContext.ChangeTracker.Clear();
            }
        }

        return PasswordSignInOutcome.InvalidCredentials;
    }

    public Task SignOutAsync(CancellationToken cancellationToken) => signInManager.SignOutAsync();

    public async Task<UserAccount?> GetSignedInAccountAsync(CancellationToken cancellationToken)
    {
        var principal = httpContextAccessor.HttpContext?.User;
        if (principal is null)
        {
            return null;
        }

        var user = await userManager.GetUserAsync(principal);
        return user is null ? null : ToUserAccount(user);
    }

    public async Task<UserAccount?> FindByIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        return user is null ? null : ToUserAccount(user);
    }

    public async Task<UserAccount?> FindByEmailAsync(EmailAddress email, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(email.Value);
        return user is null ? null : ToUserAccount(user);
    }

    public async Task<IReadOnlyList<UserAccount>> ListAsync(CancellationToken cancellationToken)
    {
        var users = await userManager.Users.ToListAsync(cancellationToken);
        return users.Select(ToUserAccount).ToList();
    }

    public async Task SetEnabledAsync(Guid userId, bool enabled, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return;
        }

        user.Enabled = enabled;
        user.UpdatedAt = timeProvider.GetUtcNow();
        await userManager.UpdateAsync(user);

        // Rotating the security stamp invalidates every existing session immediately
        // (checked on every request; see CookieEvents.OnValidatePrincipal), not only
        // disabled accounts trying to sign in again.
        await userManager.UpdateSecurityStampAsync(user);
    }

    public async Task<IReadOnlyList<string>> SetPasswordDirectAsync(
        Guid userId,
        string newPassword,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return ["Onbekende gebruiker."];
        }

        var resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
        var result = await userManager.ResetPasswordAsync(user, resetToken, newPassword);
        if (!result.Succeeded)
        {
            return TranslateErrors(result.Errors);
        }

        user.UpdatedAt = timeProvider.GetUtcNow();
        await userManager.UpdateAsync(user);
        return [];
    }

    /// <summary>
    /// Records the login timestamp on a best-effort basis. This uses Identity's
    /// optimistic-concurrency-guarded <see cref="UserManager{TUser}.UpdateAsync"/>,
    /// which regenerates <c>ConcurrencyStamp</c> (and therefore can lose a race) on
    /// every call — including unrelated concurrent updates to the same user row (e.g.
    /// two browser tabs signing in around the same moment). Bookkeeping like
    /// "last login time" must never turn an otherwise-successful authentication into a
    /// 500, so a lost race here is ignored rather than retried or propagated: the user
    /// is already signed in by this point regardless.
    /// </summary>
    private async Task RecordLastLoginBestEffortAsync(ApplicationUser user)
    {
        var now = timeProvider.GetUtcNow();
        user.LastLoginAt = now;
        user.UpdatedAt = now;

        IdentityResult result;
        try
        {
            result = await userManager.UpdateAsync(user);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Rare direct-throw path.
            await dbContext.Entry(user).ReloadAsync();
            return;
        }

        if (!result.Succeeded)
        {
            // The far more common path: UserStore.UpdateAsync catches its own
            // DbUpdateConcurrencyException internally and returns a failed
            // IdentityResult instead of throwing, WITHOUT resetting the entity's
            // tracked state — it is left as "Modified" with a now-stale concurrency
            // token. Left alone, that would silently poison the *next* unrelated
            // SaveChanges call on this same request's DbContext (e.g. writing the audit
            // event for this very login). Reloading clears it.
            await dbContext.Entry(user).ReloadAsync();
        }
    }

    private static UserAccount ToUserAccount(ApplicationUser user) =>
        new(user.Id, user.DisplayName, user.Email!, user.Enabled, user.CreatedAt, user.LastLoginAt);

    private static List<string> TranslateErrors(IEnumerable<IdentityError> errors) =>
        errors.Select(error => error.Code switch
        {
            "PasswordTooShort" => "Het wachtwoord is te kort (minimaal 12 tekens).",
            "PasswordRequiresDigit" => "Het wachtwoord moet minstens één cijfer bevatten.",
            "PasswordRequiresLower" => "Het wachtwoord moet minstens één kleine letter bevatten.",
            "PasswordRequiresUpper" => "Het wachtwoord moet minstens één hoofdletter bevatten.",
            "PasswordRequiresNonAlphanumeric" => "Het wachtwoord moet minstens één speciaal teken bevatten.",
            "PasswordRequiresUniqueChars" => "Het wachtwoord bevat te veel herhaalde tekens.",
            "DuplicateUserName" or "DuplicateEmail" => "Dit e-mailadres is al in gebruik.",
            _ => error.Description
        }).ToList();
}

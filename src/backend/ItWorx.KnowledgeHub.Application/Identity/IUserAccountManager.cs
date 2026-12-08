using ItWorx.KnowledgeHub.Domain.Identity;

namespace ItWorx.KnowledgeHub.Application.Identity;

/// <summary>
/// Application-facing port over the interactive-account store and sign-in mechanism.
/// Infrastructure implements this using ASP.NET Core Identity so password hashing,
/// lockout, security-stamp invalidation and cookie sign-in stay on a reviewed
/// implementation rather than custom crypto (see docs/12-auth-security.md).
/// </summary>
public interface IUserAccountManager
{
    Task<UserAccountCreationResult> CreateAsync(
        DisplayName displayName,
        EmailAddress email,
        string password,
        CancellationToken cancellationToken);

    /// <summary>
    /// Verifies credentials and, on success, signs the caller in with a browser cookie
    /// session. Applies lockout after repeated failures and rejects disabled accounts
    /// without confirming whether the account exists.
    /// </summary>
    Task<PasswordSignInOutcome> PasswordSignInAsync(
        EmailAddress email,
        string password,
        CancellationToken cancellationToken);

    Task SignOutAsync(CancellationToken cancellationToken);

    /// <summary>Resolves the account for the current authenticated HTTP request, or
    /// <see langword="null"/> when there is none.</summary>
    Task<UserAccount?> GetSignedInAccountAsync(CancellationToken cancellationToken);

    Task<UserAccount?> FindByIdAsync(Guid userId, CancellationToken cancellationToken);

    Task<UserAccount?> FindByEmailAsync(EmailAddress email, CancellationToken cancellationToken);

    Task<IReadOnlyList<UserAccount>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Enables/disables an account. Disabling immediately invalidates existing
    /// sessions by rotating the security stamp.</summary>
    Task SetEnabledAsync(Guid userId, bool enabled, CancellationToken cancellationToken);

    /// <summary>Sets a new password directly, bypassing Identity's own reset-token flow,
    /// because the caller (recovery redemption) has already validated a separately
    /// stored, single-use recovery token. Rotates the security stamp so any other
    /// existing session is invalidated.</summary>
    Task<IReadOnlyList<string>> SetPasswordDirectAsync(
        Guid userId,
        string newPassword,
        CancellationToken cancellationToken);
}

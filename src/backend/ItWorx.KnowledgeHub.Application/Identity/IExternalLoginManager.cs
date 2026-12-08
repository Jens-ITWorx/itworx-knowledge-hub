namespace ItWorx.KnowledgeHub.Application.Identity;

/// <summary>
/// An identity that an external OpenID Connect provider confirmed during the current
/// browser round trip (ADR-043). <see cref="ProviderKey"/> is the provider's stable
/// subject identifier. It is never shown to users and never written to audit text.
/// </summary>
public sealed record ExternalIdentity(string Provider, string ProviderKey, string ProviderDisplayName);

/// <summary>A local account's link to an external provider.</summary>
public sealed record ExternalLoginLink(string Provider, string ProviderDisplayName);

public enum ExternalSignInStatus
{
    Success,
    NotLinked,
    LockedOut,
    AccountDisabled
}

public sealed record ExternalSignInOutcome(ExternalSignInStatus Status, Guid? UserId);

public enum ExternalLinkStatus
{
    Linked,
    AlreadyLinked,
    LinkedToAnotherAccount,
    ProviderAlreadyLinked,
    UnknownUser
}

/// <summary>
/// Port over the external-login part of the account store and cookie sign-in.
/// Infrastructure implements it with ASP.NET Core Identity (<c>user_logins</c>), so
/// lockout, disabled accounts and security stamps behave exactly like password sign-in.
/// </summary>
public interface IExternalLoginManager
{
    /// <summary>
    /// Reads the identity the provider returned, from the short-lived external cookie.
    /// When <paramref name="linkingUserId"/> is set, the round trip must have been
    /// started for that same local user; otherwise <see langword="null"/> is returned.
    /// </summary>
    Task<ExternalIdentity?> ReadExternalIdentityAsync(Guid? linkingUserId, CancellationToken cancellationToken);

    /// <summary>Signs in the local account linked to <paramref name="identity"/>.
    /// Never creates an account.</summary>
    Task<ExternalSignInOutcome> SignInAsync(ExternalIdentity identity, CancellationToken cancellationToken);

    Task<ExternalLinkStatus> LinkAsync(Guid userId, ExternalIdentity identity, CancellationToken cancellationToken);

    /// <summary>Removes the link. Other sessions of the user end (security stamp);
    /// the current session is re-issued.</summary>
    Task<bool> UnlinkAsync(Guid userId, string provider, CancellationToken cancellationToken);

    Task<IReadOnlyList<ExternalLoginLink>> ListAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Removes the short-lived external cookie.</summary>
    Task ClearExternalIdentityAsync(CancellationToken cancellationToken);
}

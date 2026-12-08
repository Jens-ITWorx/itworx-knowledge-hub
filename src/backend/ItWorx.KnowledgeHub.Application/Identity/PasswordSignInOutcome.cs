namespace ItWorx.KnowledgeHub.Application.Identity;

public enum PasswordSignInStatus
{
    Success,
    InvalidCredentials,
    LockedOut,
    AccountDisabled
}

public sealed record PasswordSignInOutcome(PasswordSignInStatus Status, UserAccount? Account)
{
    public static PasswordSignInOutcome Success(UserAccount account) =>
        new(PasswordSignInStatus.Success, account);

    public static readonly PasswordSignInOutcome InvalidCredentials =
        new(PasswordSignInStatus.InvalidCredentials, null);

    public static readonly PasswordSignInOutcome LockedOut =
        new(PasswordSignInStatus.LockedOut, null);

    public static readonly PasswordSignInOutcome AccountDisabled =
        new(PasswordSignInStatus.AccountDisabled, null);
}

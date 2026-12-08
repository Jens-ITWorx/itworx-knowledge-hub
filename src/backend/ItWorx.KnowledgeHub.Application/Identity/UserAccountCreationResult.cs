namespace ItWorx.KnowledgeHub.Application.Identity;

public enum UserAccountCreationStatus
{
    Success,
    EmailAlreadyInUse,
    PasswordRejected
}

public sealed record UserAccountCreationResult(
    UserAccountCreationStatus Status,
    UserAccount? Account,
    IReadOnlyList<string> Errors)
{
    public static UserAccountCreationResult Success(UserAccount account) =>
        new(UserAccountCreationStatus.Success, account, []);

    public static UserAccountCreationResult EmailAlreadyInUse() =>
        new(UserAccountCreationStatus.EmailAlreadyInUse, null, ["Dit e-mailadres is al in gebruik."]);

    public static UserAccountCreationResult PasswordRejected(IReadOnlyList<string> errors) =>
        new(UserAccountCreationStatus.PasswordRejected, null, errors);
}

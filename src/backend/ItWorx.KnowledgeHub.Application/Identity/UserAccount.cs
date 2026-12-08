namespace ItWorx.KnowledgeHub.Application.Identity;

/// <summary>Application-level projection of an interactive local account. Never carries
/// the password hash, security stamp or any other secret material.</summary>
public sealed record UserAccount(
    Guid Id,
    string DisplayName,
    string Email,
    bool Enabled,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt);

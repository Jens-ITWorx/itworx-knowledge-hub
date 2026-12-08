namespace ItWorx.KnowledgeHub.Contracts.Admin;

public sealed record UserSummaryResponse(
    Guid Id,
    string DisplayName,
    string Email,
    string Role,
    bool Enabled,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt);

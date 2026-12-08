namespace ItWorx.KnowledgeHub.Contracts.Admin;

public sealed record CreateUserRequest(
    string DisplayName,
    string Email,
    string Password,
    string Role);

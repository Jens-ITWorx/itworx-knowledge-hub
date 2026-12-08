namespace ItWorx.KnowledgeHub.Contracts.Admin;

/// <summary>Both fields are optional so an administrator can change role and/or enabled
/// state independently; omitted fields (<see langword="null"/>) are left unchanged.</summary>
public sealed record UpdateUserRequest(string? Role, bool? Enabled);

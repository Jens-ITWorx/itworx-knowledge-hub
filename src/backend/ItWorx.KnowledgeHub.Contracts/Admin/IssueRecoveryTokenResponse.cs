namespace ItWorx.KnowledgeHub.Contracts.Admin;

/// <summary>
/// The raw recovery token is shown exactly once, in this response, to the administrator
/// who issued it. Only a non-reversible verifier is ever persisted.
/// </summary>
public sealed record IssueRecoveryTokenResponse(string Token, DateTimeOffset ExpiresAt);

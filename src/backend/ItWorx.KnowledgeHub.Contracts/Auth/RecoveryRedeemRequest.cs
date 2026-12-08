namespace ItWorx.KnowledgeHub.Contracts.Auth;

public sealed record RecoveryRedeemRequest(string Token, string NewPassword);

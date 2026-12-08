namespace ItWorx.KnowledgeHub.Contracts.Setup;

public sealed record CompleteSetupRequest(
    string WorkspaceName,
    string DisplayName,
    string Email,
    string Password);

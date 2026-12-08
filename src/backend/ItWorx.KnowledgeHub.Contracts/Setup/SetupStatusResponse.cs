namespace ItWorx.KnowledgeHub.Contracts.Setup;

/// <summary>Reveals only whether first-run setup is still required — never any other
/// installation detail — so an unauthenticated caller cannot learn more than necessary
/// (see docs/12-auth-security.md, "Unauthenticated requests never reveal...").</summary>
public sealed record SetupStatusResponse(bool SetupRequired);

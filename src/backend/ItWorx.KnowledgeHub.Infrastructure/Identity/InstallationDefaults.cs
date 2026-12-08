namespace ItWorx.KnowledgeHub.Infrastructure.Identity;

/// <summary>Values used the first time the singleton installation row is created. Bound
/// from configuration/assembly metadata at startup, not hardcoded per environment.</summary>
public sealed record InstallationDefaults(
    string ProductVersion,
    string SchemaVersion,
    string PrimaryLocale,
    string TimeZone);

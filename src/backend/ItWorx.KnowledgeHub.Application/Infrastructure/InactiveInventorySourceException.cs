namespace ItWorx.KnowledgeHub.Application.Infrastructure;

/// <summary>The registered inventory source was disabled or has an incompatible kind
/// when the import transaction acquired its source-row lock.</summary>
public sealed class InactiveInventorySourceException : Exception
{
}

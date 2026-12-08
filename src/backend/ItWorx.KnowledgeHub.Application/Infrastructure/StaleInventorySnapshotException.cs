namespace ItWorx.KnowledgeHub.Application.Infrastructure;

public sealed class StaleInventorySnapshotException : Exception
{
    public StaleInventorySnapshotException() : base("De snapshot is ouder dan de laatst verwerkte inventaris.") { }
}

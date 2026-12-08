namespace ItWorx.KnowledgeHub.Infrastructure.Persistence;

/// <summary>DI-registered wrapper around the application's own built connection
/// string, so consumers needing a raw <c>NpgsqlConnection</c> (backup/restore, schema
/// checks) do not each re-read configuration independently.</summary>
public sealed record DatabaseConnectionOptions(string ConnectionString);

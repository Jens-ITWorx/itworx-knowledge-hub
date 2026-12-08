using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence;

/// <summary>The single place the application's own PostgreSQL connection string is
/// assembled from configuration — used both by the EF Core <c>DbContext</c>
/// registration and by <c>Operations</c> services (backup/restore, schema-compatibility
/// checks) that need a raw <c>NpgsqlConnection</c> alongside EF Core.</summary>
public static class DatabaseConnectionStringFactory
{
    public static string Build(IConfiguration configuration)
    {
        var host = configuration["KnowledgeHub:Database:Host"] ?? "localhost";
        var port = configuration["KnowledgeHub:Database:Port"] ?? "5432";
        var database = configuration["KnowledgeHub:Database:Name"] ?? "knowledge_hub";
        var username = configuration["KnowledgeHub:Database:Username"] ?? "knowledge_hub";
        var password = configuration["KnowledgeHub:Database:Password"] ?? string.Empty;
        var includeErrorDetail = configuration["KnowledgeHub:Database:IncludeErrorDetail"] ?? "false";

        return new Npgsql.NpgsqlConnectionStringBuilder
        {
            Host = host,
            Port = int.Parse(port, CultureInfo.InvariantCulture),
            Database = database,
            Username = username,
            Password = password,
            IncludeErrorDetail = bool.Parse(includeErrorDetail)
        }.ConnectionString;
    }
}

using Npgsql;

namespace ItWorx.KnowledgeHub.Infrastructure.Operations;

/// <summary>Discovers the current base tables directly from
/// <c>information_schema</c> rather than a hand-maintained list — backup/restore never
/// silently drift out of sync with the schema as new migrations add tables.</summary>
internal static class TableDiscovery
{
    /// <summary>Never backed up or restored as data: EF Core's own migration-history
    /// bookkeeping table. A restore target is expected to already be migrated by the
    /// *running* application build (docs/18-backup-restore.md restore workflow step
    /// 6-7: start the compatible application, then apply migrations) — copying the
    /// source's history rows over the target's own would be redundant at best and
    /// confusing at worst, never a legitimate "user data" table.</summary>
    private const string MigrationsHistoryTable = "__EFMigrationsHistory";

    public static async Task<IReadOnlyList<string>> DiscoverBaseTablesAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT table_name
            FROM information_schema.tables
            WHERE table_schema = 'public' AND table_type = 'BASE TABLE' AND table_name <> @migrationsHistoryTable
            ORDER BY table_name
            """;

        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("migrationsHistoryTable", MigrationsHistoryTable);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var tables = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (await reader.ReadAsync(cancellationToken))
        {
            var table = PostgresIdentifierSafety.RequireSafe(reader.GetString(0));
            if (!seen.Add(table))
                throw new InvalidOperationException("De database bevat dubbele tabelnamen.");
            tables.Add(table);
        }

        return tables;
    }

    /// <summary>Every identity-generated column (<c>table, column</c>) in the public
    /// schema — used to reset each identity sequence after a raw binary restore, since
    /// <c>COPY ... FORMAT BINARY</c> writes the previously assigned values verbatim
    /// without advancing the underlying sequence (ADR-016 decision 2).</summary>
    public static async Task<IReadOnlyList<(string Table, string Column)>> DiscoverIdentityColumnsAsync(
        NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT table_name, column_name
            FROM information_schema.columns
            WHERE table_schema = 'public' AND is_identity = 'YES'
            ORDER BY table_name, column_name
            """;

        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var columns = new List<(string, string)>();
        var seen = new HashSet<(string Table, string Column)>();
        while (await reader.ReadAsync(cancellationToken))
        {
            var table = PostgresIdentifierSafety.RequireSafe(reader.GetString(0));
            var column = PostgresIdentifierSafety.RequireSafe(reader.GetString(1));
            if (!seen.Add((table, column)))
                throw new InvalidOperationException("De database bevat dubbele identiteitskolommen.");
            columns.Add((table, column));
        }

        return columns;
    }
}

/// <summary>
/// The application schema uses PostgreSQL's ordinary ASCII snake-case identifiers.
/// Restrict names read from the catalog and backup manifests before they are inserted
/// into SQL, rather than trusting a quoted value or a signed manifest to be a valid
/// SQL identifier.
/// </summary>
internal static class PostgresIdentifierSafety
{
    internal static string RequireSafe(string? identifier)
    {
        if (identifier is not { Length: > 0 and <= 63 }
            || !identifier.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
        {
            throw new InvalidOperationException("De back-up bevat een onveilige PostgreSQL-identificatie.");
        }

        return identifier;
    }

    internal static void ValidateUniqueTableNames(IEnumerable<string?> tableNames)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tableName in tableNames)
        {
            var safeName = RequireSafe(tableName);
            if (!seen.Add(safeName))
                throw new InvalidOperationException("Het back-upmanifest bevat dubbele tabelnamen.");
        }
    }
}

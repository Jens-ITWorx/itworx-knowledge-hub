using Npgsql;
using Testcontainers.PostgreSql;

namespace ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;

/// <summary>
/// One disposable PostgreSQL server for the whole assembly run, normally a
/// Testcontainer. A socket-free runner can supply an isolated PostgreSQL server
/// with a verified lease. Individual test classes
/// each get an isolated logical database on this shared server instance via
/// <see cref="KnowledgeHubIntegrationFactory"/>, so tests never share mutable rows.
/// </summary>
public sealed class PostgresContainerFixture : IAsyncLifetime
{
    private const string SharedNetworkAlias = "knowledge-hub-postgres";
    private const string AdminDatabase = "knowledge_hub_admin";
    private static readonly string? SharedNetworkName =
        Environment.GetEnvironmentVariable("TESTCONTAINERS_NETWORK");

    private readonly string? _disposableLease =
        Environment.GetEnvironmentVariable("KNOWLEDGE_HUB_DISPOSABLE_POSTGRES_LEASE");
    private readonly int? _loopbackPort;
    private readonly PostgreSqlContainer? _container;

    public PostgresContainerFixture()
    {
        var portSetting = Environment.GetEnvironmentVariable("KNOWLEDGE_HUB_DISPOSABLE_POSTGRES_LOOPBACK_PORT");
        if (_disposableLease is null)
        {
            if (portSetting is not null)
            {
                throw new InvalidOperationException("A loopback test port requires a disposable PostgreSQL lease.");
            }

            _container = BuildContainer();
        }
        else if (!Guid.TryParseExact(_disposableLease, "N", out _))
        {
            throw new InvalidOperationException("A disposable PostgreSQL test lease must be a 32-character GUID.");
        }
        else if (portSetting is not null)
        {
            if (!ushort.TryParse(portSetting, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var port) || port == 0)
            {
                throw new InvalidOperationException("The disposable PostgreSQL loopback port must be in the range 1–65535.");
            }

            _loopbackPort = port;
        }
    }

    public string Host => _loopbackPort.HasValue ? "127.0.0.1"
        : UsesSharedNetwork || _container is null ? SharedNetworkAlias : _container.Hostname;

    public int Port => _loopbackPort ?? (UsesSharedNetwork || _container is null ? 5432 : _container.GetMappedPublicPort(5432));

    public string AdminConnectionString => _container is null
        ? new NpgsqlConnectionStringBuilder
        {
            Host = Host,
            Port = Port,
            Database = AdminDatabase,
            Username = Username,
            Password = Password,
        }.ConnectionString
        : new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Host = Host,
            Port = Port,
        }.ConnectionString;

    public static string Username => "knowledge_hub";

    public static string Password => "integration-test-only";

    public async Task InitializeAsync()
    {
        if (_container is not null)
        {
            await _container.StartAsync();
            return;
        }

        // The preprovisioned service must prove that it is the new, disposable
        // fixture before any test can create, migrate or drop a database.
        await using var connection = new NpgsqlConnection(AdminConnectionString);
        await connection.OpenAsync();
        await using var proof = new NpgsqlCommand(
            "SELECT token FROM public.verification_lease WHERE current_setting('server_version_num') = '180004'",
            connection);
        if (await proof.ExecuteScalarAsync() as string != _disposableLease)
        {
            throw new InvalidOperationException("The disposable PostgreSQL test fixture did not prove its lease.");
        }
    }

    public Task DisposeAsync() => _container is null ? Task.CompletedTask : _container.DisposeAsync().AsTask();

    private static bool UsesSharedNetwork => !string.IsNullOrWhiteSpace(SharedNetworkName);

    private static PostgreSqlContainer BuildContainer()
    {
        var builder = new PostgreSqlBuilder(
                "postgres:18.4-bookworm@sha256:882236b897e39051d2368c5ccc6cda944904723506b2dfc97f2a8f5bc9afa382")
            .WithDatabase(AdminDatabase)
            .WithUsername(Username)
            .WithPassword(Password)
            .WithLabel("tech.itworx.cleanup-allowed", "true")
            .WithLabel("tech.itworx.scope", "knowledge-hub-test")
            .WithLabel("tech.itworx.cleanup-owner", "backend-tests-" + Guid.NewGuid().ToString("N"))
            .WithLabel("tech.itworx.expires-at", DateTimeOffset.UtcNow.AddHours(6).ToString("O", System.Globalization.CultureInfo.InvariantCulture));

        if (UsesSharedNetwork)
        {
            builder = builder
                .WithNetwork(SharedNetworkName!)
                .WithNetworkAliases(SharedNetworkAlias);
        }

        return builder.Build();
    }
}

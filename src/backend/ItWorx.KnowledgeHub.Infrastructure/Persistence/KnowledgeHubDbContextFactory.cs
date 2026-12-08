using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence;

/// <summary>
/// Lets `dotnet ef migrations add/remove` run directly against this project without
/// needing the API host or a live database — only used at design time.
/// </summary>
public sealed class KnowledgeHubDbContextFactory : IDesignTimeDbContextFactory<KnowledgeHubDbContext>
{
    public KnowledgeHubDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("KNOWLEDGE_HUB_DESIGN_TIME_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=knowledge_hub;Username=knowledge_hub;Password=public-fixture";

        var optionsBuilder = new DbContextOptionsBuilder<KnowledgeHubDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(
                typeof(KnowledgeHubDbContext).Assembly.GetName().Name))
            .UseSnakeCaseNamingConvention();

        return new KnowledgeHubDbContext(optionsBuilder.Options);
    }
}

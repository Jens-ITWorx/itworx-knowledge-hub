namespace ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;

[CollectionDefinition(Name)]
public sealed class PostgresTestGroup : ICollectionFixture<PostgresContainerFixture>
{
    public const string Name = "Postgres";
}

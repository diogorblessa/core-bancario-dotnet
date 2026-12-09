namespace CoreBanking.Ledger.IntegrationTests.Infrastructure;

// Tests in this collection share the containers and run one at a time.
[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>, ICollectionFixture<RabbitMqFixture>
{
    public const string Name = "SqlServer";
}

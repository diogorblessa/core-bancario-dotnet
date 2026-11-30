namespace CoreBanking.Ledger.IntegrationTests.Infrastructure;

// Tests in this collection share the container and run one at a time.
[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SqlServer";
}

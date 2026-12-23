namespace CoreBanking.Credit.IntegrationTests.Infrastructure;

// Tests in this collection share the container and run one at a time.
[CollectionDefinition(Name)]
public sealed class CreditCollection : ICollectionFixture<CreditFixture>
{
    public const string Name = "Credit";
}

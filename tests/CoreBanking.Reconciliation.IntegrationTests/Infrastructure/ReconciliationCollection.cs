namespace CoreBanking.Reconciliation.IntegrationTests.Infrastructure;

// Tests in this collection share the containers and run one at a time.
[CollectionDefinition(Name)]
public sealed class ReconciliationCollection : ICollectionFixture<ReconciliationFixture>
{
    public const string Name = "Reconciliation";
}

using CoreBanking.Ledger.Contracts.Customers;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Ledger.IntegrationTests.Customers;

[Collection(SqlServerCollection.Name)]
public sealed class CustomerLookupTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task CustomerLookup_ReturnsNameDocumentAndAccountCode()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var setup = fixture.CreateScope();
        var created = await setup.CreateCustomerAsync(ct);
        var customer = (await setup.Db.Customers.FindAsync([created.CustomerId], ct))!;

        await using var scope = fixture.Scopes.CreateAsyncScope();
        var lookup = scope.ServiceProvider.GetRequiredService<ICustomerLookup>();

        // The unknown id is left out of the result.
        var found = await lookup.GetAsync([created.CustomerId, Guid.NewGuid()], ct);

        Assert.Equal(
            new CustomerSummary(created.CustomerId, customer.Name, customer.Document.Value, created.AccountCode),
            Assert.Single(found));
    }
}

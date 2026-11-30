using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Customers;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

namespace CoreBanking.Ledger.IntegrationTests.Persistence;

[Collection(SqlServerCollection.Name)]
public sealed class CustomerPersistenceTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task NextCustomerNumber_IsSequential()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = fixture.CreateScope();

        var first = await scope.Customers.NextCustomerNumberAsync(ct);
        var second = await scope.Customers.NextCustomerNumberAsync(ct);

        Assert.Equal(first + 1, second);
    }

    [Fact]
    public async Task ConcurrentRegistrationOfSameDocument_ThrowsAlreadyRegistered()
    {
        var ct = TestContext.Current.CancellationToken;
        var document = CpfNumber.Parse(TestCpf.Next());

        // Both requests passed the ExistsByDocumentAsync check; only the unique index stops the second.
        await using var first = fixture.CreateScope();
        await using var second = fixture.CreateScope();
        first.Customers.Add(Customer.Register("Cliente Fictício A", document));
        second.Customers.Add(Customer.Register("Cliente Fictício B", document));

        await first.UnitOfWork.SaveChangesAsync(ct);
        var ex = await Assert.ThrowsAsync<DomainException>(() => second.UnitOfWork.SaveChangesAsync(ct));

        Assert.Equal("customer.document_already_registered", ex.Code);

        await using var reader = fixture.CreateScope();
        Assert.True(await reader.Customers.ExistsByDocumentAsync(document, ct));
    }
}

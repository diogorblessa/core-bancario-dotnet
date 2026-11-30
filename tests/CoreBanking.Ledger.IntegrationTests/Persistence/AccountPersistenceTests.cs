using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Accounts;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

namespace CoreBanking.Ledger.IntegrationTests.Persistence;

[Collection(SqlServerCollection.Name)]
public sealed class AccountPersistenceTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task ConcurrentUpdateOnSameCustomerAccount_ThrowsConcurrencyConflict()
    {
        var ct = TestContext.Current.CancellationToken;
        Guid accountId;

        await using (var setup = fixture.CreateScope())
        {
            accountId = (await setup.CreateCustomerAsync(ct)).AccountId;
        }

        // Two requests read the same rowversion; the second save must not overwrite the first.
        await using var first = fixture.CreateScope();
        await using var second = fixture.CreateScope();
        var firstCopy = await first.Accounts.GetByIdAsync(accountId, ct);
        var secondCopy = await second.Accounts.GetByIdAsync(accountId, ct);
        firstCopy!.Apply(PostingSide.Credit, Money.Of(10m));
        secondCopy!.Apply(PostingSide.Credit, Money.Of(20m));

        await first.UnitOfWork.SaveChangesAsync(ct);

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => second.UnitOfWork.SaveChangesAsync(ct));
    }
}

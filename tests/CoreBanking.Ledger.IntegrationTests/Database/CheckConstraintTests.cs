using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Ledger.IntegrationTests.Database;

// The domain already refuses these values. The CHECK constraints refuse them in the database too, for whatever writes
// without going through the domain: a manual script, a wrong migration, another module (DEBT-005). Each insert points
// at a real entry and account, so only the CHECK can fail.
[Collection(SqlServerCollection.Name)]
public sealed class CheckConstraintTests(SqlServerFixture fixture)
{
    // The statement conflicted with a constraint.
    private const int ConstraintConflict = 547;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Posting_WithZeroAmount_IsRejected()
    {
        var (entryId, accountId) = await BookEntryAsync();

        var error = await Assert.ThrowsAsync<SqlException>(() => InsertPostingAsync(entryId, accountId, "Debit", 0m));

        Assert.Equal(ConstraintConflict, error.Number);
        Assert.Contains("CK_Postings_Amount_Positive", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Posting_WithUnknownSide_IsRejected()
    {
        var (entryId, accountId) = await BookEntryAsync();

        var error = await Assert.ThrowsAsync<SqlException>(() => InsertPostingAsync(entryId, accountId, "Sideways", 1m));

        Assert.Equal(ConstraintConflict, error.Number);
        Assert.Contains("CK_Postings_Side", error.Message, StringComparison.Ordinal);
    }

    // The database's collation ignores case, and comparing strings ignores trailing spaces. The balance query groups
    // by Side and the code compares the group's value exactly, so a posting saved as "debit" would vanish from it.
    [Theory]
    [InlineData("debit")]
    [InlineData("CREDIT")]
    [InlineData("Debit ")]
    public async Task Posting_WithSideNotSpelledExactly_IsRejected(string side)
    {
        var (entryId, accountId) = await BookEntryAsync();

        var error = await Assert.ThrowsAsync<SqlException>(() => InsertPostingAsync(entryId, accountId, side, 1m));

        Assert.Equal(ConstraintConflict, error.Number);
        Assert.Contains("CK_Postings_Side", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CustomerAccount_WithNegativeBalance_IsRejected()
    {
        await using var scope = fixture.CreateScope();
        var customer = await scope.CreateCustomerAsync(Ct);

        var error = await Assert.ThrowsAsync<SqlException>(() => scope.Db.Database.ExecuteSqlAsync(
            $"UPDATE ledger.Accounts SET CurrentBalance = -0.01 WHERE Id = {customer.AccountId}", Ct));

        Assert.Equal(ConstraintConflict, error.Number);
        Assert.Contains("CK_Accounts_CustomerBalance_NonNegative", error.Message, StringComparison.Ordinal);
    }

    private async Task<(Guid EntryId, Guid AccountId)> BookEntryAsync()
    {
        await using var scope = fixture.CreateScope();
        var customer = await scope.CreateCustomerAsync(Ct);
        var deposit = await scope.DepositAsync(customer.AccountId, 10m, LedgerClock.Today(TimeProvider.System), Ct);

        return (deposit.JournalEntryId, customer.AccountId);
    }

    private async Task InsertPostingAsync(Guid entryId, Guid accountId, string side, decimal amount)
    {
        await using var scope = fixture.CreateScope();
        await scope.Db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO ledger.Postings (Id, AccountId, Side, Amount, JournalEntryId)
            VALUES (NEWID(), {accountId}, {side}, {amount}, {entryId})
            """,
            Ct);
    }
}

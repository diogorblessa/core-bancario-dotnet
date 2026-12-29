using CoreBanking.Credit.IntegrationTests.Infrastructure;
using CoreBanking.Testing.Database;

using Microsoft.Data.SqlClient;

namespace CoreBanking.Credit.IntegrationTests.Database;

// The API's login reads and writes the credit schema's data (DEBT-007), but not the migrator's record of the migrations
// it applied: a deleted row breaks the next deploy, an inserted one makes the migrator skip a migration. The WHERE 1 = 0
// keeps the rows even if the permission were wrongly granted; the server checks it all the same.
[Collection(CreditCollection.Name)]
public sealed class DatabasePermissionTests(CreditFixture fixture)
{
    private const int PermissionDenied = 229;

    [Theory]
    [InlineData("INSERT INTO credit.__EFMigrationsHistory SELECT N'Probe', N'0' WHERE 1 = 0")]
    [InlineData("UPDATE credit.__EFMigrationsHistory SET ProductVersion = ProductVersion WHERE 1 = 0")]
    [InlineData("DELETE FROM credit.__EFMigrationsHistory WHERE 1 = 0")]
    public async Task ApiLogin_WriteToMigrationsHistory_IsDenied(string sql) => await AssertDeniedAsync(sql);

    // A contract is settled or rejected, never deleted.
    [Theory]
    [InlineData("LoanContracts")]
    [InlineData("Installments")]
    public async Task ApiLogin_Delete_IsDenied(string table) =>
        await AssertDeniedAsync($"DELETE FROM credit.{table} WHERE 1 = 0");

    private async Task AssertDeniedAsync(string sql)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new SqlConnection(TestLogins.ConnectionString(
            fixture.AdminConnectionString, CreditFixture.LedgerDatabase, TestLogins.CoreBankingApi));

        var error = await Assert.ThrowsAsync<SqlException>(async () =>
        {
            await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(ct);
        });

        Assert.Equal(PermissionDenied, error.Number);
    }
}

using CoreBanking.Reconciliation.IntegrationTests.Infrastructure;
using CoreBanking.Testing.Database;

using Microsoft.Data.SqlClient;

namespace CoreBanking.Reconciliation.IntegrationTests.Database;

// The service connects with its own login, which only reads and writes data (DEBT-007). The schema belongs to the
// migrator.
[Collection(ReconciliationCollection.Name)]
public sealed class DatabasePermissionTests(ReconciliationFixture fixture)
{
    // Permission denied on an object; CREATE TABLE permission denied in the database.
    private const int PermissionDenied = 229;

    private const int CreateTableDenied = 262;

    [Fact]
    public async Task ServiceLogin_CreateTable_IsDenied() =>
        await AssertServiceLoginFailsAsync("CREATE TABLE reconciliation.PermissionProbe (Id int)", CreateTableDenied);

    // Nor the migrator's record of the migrations it applied. The WHERE 1 = 0 keeps the rows even if the permission were
    // wrongly granted; the server checks it all the same.
    [Theory]
    [InlineData("INSERT INTO reconciliation.__EFMigrationsHistory SELECT N'Probe', N'0' WHERE 1 = 0")]
    [InlineData("UPDATE reconciliation.__EFMigrationsHistory SET ProductVersion = ProductVersion WHERE 1 = 0")]
    [InlineData("DELETE FROM reconciliation.__EFMigrationsHistory WHERE 1 = 0")]
    public async Task ServiceLogin_WriteToMigrationsHistory_IsDenied(string sql) =>
        await AssertServiceLoginFailsAsync(sql, PermissionDenied);

    private async Task AssertServiceLoginFailsAsync(string sql, int expectedError)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new SqlConnection(TestLogins.ConnectionString(
            fixture.AdminConnectionString, ReconciliationFixture.ReconciliationDatabase, TestLogins.ReconciliationService));

        var error = await Assert.ThrowsAsync<SqlException>(async () =>
        {
            await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(ct);
        });

        Assert.Equal(expectedError, error.Number);
    }
}

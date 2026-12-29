using CoreBanking.Ledger.IntegrationTests.Infrastructure;
using CoreBanking.Testing.Database;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Ledger.IntegrationTests.Database;

// The API connects with its own login, which only reads and writes data (DEBT-007). In the ledger, not even that: a
// booked entry is never changed or deleted, a reversal books another one. The WHERE 1 = 0 keeps the rows even if a
// permission were wrongly granted; the server checks the permission all the same.
[Collection(SqlServerCollection.Name)]
public sealed class DatabasePermissionTests(SqlServerFixture fixture)
{
    // Permission denied on an object; CREATE TABLE permission denied in the database.
    private const int PermissionDenied = 229;

    private const int CreateTableDenied = 262;

    // TRUNCATE TABLE and ALTER TABLE answer a missing permission as if the table did not exist.
    private const int TableNotFoundOrDenied = 1088;

    private const int LoginFailed = 18456;

    private const int CannotOpenDatabase = 4060;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IReadOnlyDictionary<string, string> ScriptVariables =>
        TestLogins.ScriptVariables(SqlServerFixture.LedgerDatabase, SqlServerFixture.ReconciliationDatabase);

    private string ApiPassword => new SqlConnectionStringBuilder(fixture.ApiConnectionString).Password;

    [Fact]
    public async Task ApiLogin_DeleteOnPostings_IsDenied() =>
        await AssertApiLoginFailsAsync("DELETE FROM ledger.Postings WHERE 1 = 0", PermissionDenied);

    [Fact]
    public async Task ApiLogin_UpdateOnPostings_IsDenied() =>
        await AssertApiLoginFailsAsync("UPDATE ledger.Postings SET Amount = Amount WHERE 1 = 0", PermissionDenied);

    [Fact]
    public async Task ApiLogin_UpdateOnJournalEntries_IsDenied() =>
        await AssertApiLoginFailsAsync(
            "UPDATE ledger.JournalEntries SET Description = Description WHERE 1 = 0", PermissionDenied);

    [Fact]
    public async Task ApiLogin_DeleteOnJournalEntries_IsDenied() =>
        await AssertApiLoginFailsAsync("DELETE FROM ledger.JournalEntries WHERE 1 = 0", PermissionDenied);

    [Fact]
    public async Task ApiLogin_CreateTable_IsDenied() =>
        await AssertApiLoginFailsAsync("CREATE TABLE ledger.PermissionProbe (Id int)", CreateTableDenied);

    // The migrator records there which migrations it applied: a deleted row breaks the next deploy, an inserted one makes
    // the migrator skip a migration.
    [Theory]
    [InlineData("INSERT INTO ledger.__EFMigrationsHistory SELECT N'Probe', N'0' WHERE 1 = 0")]
    [InlineData("UPDATE ledger.__EFMigrationsHistory SET ProductVersion = ProductVersion WHERE 1 = 0")]
    [InlineData("DELETE FROM ledger.__EFMigrationsHistory WHERE 1 = 0")]
    public async Task ApiLogin_WriteToMigrationsHistory_IsDenied(string sql) =>
        await AssertApiLoginFailsAsync(sql, PermissionDenied);

    // The classic ways around the DENY and the CHECKs: TRUNCATE needs ALTER, not DELETE, and NOCHECK turns constraints
    // off. The role has no ALTER. The transaction undoes whatever would get through.
    [Fact]
    public async Task ApiLogin_TruncateOnPostings_IsDenied() =>
        await AssertApiLoginFailsAsync(
            "BEGIN TRANSACTION; TRUNCATE TABLE ledger.Postings; ROLLBACK;", TableNotFoundOrDenied);

    [Fact]
    public async Task ApiLogin_TurnOffConstraintsOnPostings_IsDenied() =>
        await AssertApiLoginFailsAsync(
            "BEGIN TRANSACTION; ALTER TABLE ledger.Postings NOCHECK CONSTRAINT ALL; ROLLBACK;", TableNotFoundOrDenied);

    // Nothing in the ledger is deleted, except the expired idempotency keys: an account is closed, not removed.
    [Theory]
    [InlineData("Accounts")]
    [InlineData("AccountingCalendar")]
    [InlineData("Customers")]
    [InlineData("OutboxMessages")]
    public async Task ApiLogin_DeleteOnOtherTables_IsDenied(string table) =>
        await AssertApiLoginFailsAsync($"DELETE FROM ledger.{table} WHERE 1 = 0", PermissionDenied);

    // The idempotency cleanup deletes the expired keys with this login.
    [Fact]
    public async Task ApiLogin_DeleteOnIdempotencyRecords_IsAllowed() =>
        await RunAsApiAsync("DELETE FROM ledger.IdempotencyRecords WHERE 1 = 0");

    // The tests run the relay, the cleanup and the handlers in these scopes, so they connect as the API does: a
    // permission the API loses fails those tests too.
    [Fact]
    public async Task TestScopes_ConnectWithTheApiLogin()
    {
        await using var scope = fixture.CreateScope();

        var login = await scope.Db.Database.SqlQuery<string>($"SELECT SUSER_NAME() AS [Value]").SingleAsync(Ct);

        Assert.Equal(TestLogins.CoreBankingApi, login);
    }

    // The migrator no longer creates the databases, so the script turns on what EF Core turned on when it did (ADR 0008).
    [Fact]
    public async Task InitScript_TurnsOnReadCommittedSnapshot()
    {
        await using var connection = new SqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT name FROM sys.databases
            WHERE name IN ('CoreBankingTests', 'CoreBankingReconciliationTests', 'keycloak') AND is_read_committed_snapshot_on = 1
            ORDER BY name
            """;
        var names = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(Ct))
        {
            while (await reader.ReadAsync(Ct))
            {
                names.Add(reader.GetString(0));
            }
        }

        Assert.Equal(["CoreBankingReconciliationTests", "CoreBankingTests", "keycloak"], names);
    }

    // Keycloak creates and migrates its own tables, so its login owns its database, and only that one.
    [Fact]
    public async Task KeycloakLogin_CreateTableInItsDatabase_IsAllowed() =>
        await RunAsKeycloakAsync(
            TestLogins.KeycloakDatabase, "BEGIN TRANSACTION; CREATE TABLE dbo.PermissionProbe (Id int); ROLLBACK;");

    [Theory]
    [InlineData(SqlServerFixture.LedgerDatabase)]
    [InlineData(SqlServerFixture.ReconciliationDatabase)]
    public async Task KeycloakLogin_OpenAnotherDatabase_IsDenied(string database)
    {
        var error = await Assert.ThrowsAsync<SqlException>(() => RunAsKeycloakAsync(database, "SELECT 1"));

        Assert.Equal(CannotOpenDatabase, error.Number);
    }

    // The compose runs it on every start, over databases and logins that already exist.
    [Fact]
    public async Task InitScript_RunsTwiceWithoutError()
    {
        await DatabaseInitScript.RunAsync(fixture.AdminConnectionString, ScriptVariables, Ct);

        // The API's login still opens its database after the second run.
        await RunAsApiWithoutPoolAsync("SELECT COUNT(*) FROM ledger.Accounts", ApiPassword);
    }

    // The script's ALTER LOGIN is how a password changed in .env reaches the database on the next start.
    [Fact]
    public async Task InitScript_RunAgainWithAnotherPassword_ChangesIt()
    {
        const string newPassword = "Test_Ledger_Rotated_2026!";
        var variables = new Dictionary<string, string>(ScriptVariables) { ["CoreBankingApiPassword"] = newPassword };

        try
        {
            await DatabaseInitScript.RunAsync(fixture.AdminConnectionString, variables, Ct);

            await RunAsApiWithoutPoolAsync("SELECT 1", newPassword);
            var error = await Assert.ThrowsAsync<SqlException>(() => RunAsApiWithoutPoolAsync("SELECT 1", ApiPassword));
            Assert.Equal(LoginFailed, error.Number);
        }
        finally
        {
            await DatabaseInitScript.RunAsync(fixture.AdminConnectionString, ScriptVariables, Ct);
        }
    }

    private async Task AssertApiLoginFailsAsync(string sql, int expectedError)
    {
        var error = await Assert.ThrowsAsync<SqlException>(() => RunAsApiAsync(sql));

        Assert.Equal(expectedError, error.Number);
    }

    private Task RunAsApiAsync(string sql) => RunAsync(fixture.ApiConnectionString, sql);

    private Task RunAsKeycloakAsync(string database, string sql) =>
        RunAsync(TestLogins.ConnectionString(fixture.AdminConnectionString, database, TestLogins.Keycloak), sql);

    private static async Task RunAsync(string connectionString, string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(Ct);
    }

    // A new login every time: with Pooling = false, the connection is never one the pool kept from before.
    private async Task RunAsApiWithoutPoolAsync(string sql, string password)
    {
        var login = new SqlConnectionStringBuilder(fixture.ApiConnectionString) { Password = password, Pooling = false };
        await using var connection = new SqlConnection(login.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(Ct);
    }
}

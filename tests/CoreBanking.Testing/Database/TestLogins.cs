using Microsoft.Data.SqlClient;

namespace CoreBanking.Testing.Database;

// The logins db/init/init.sql creates, with the passwords of the throwaway test containers. Each login has its own
// password, so a script that gives one login another's password fails the tests. SQL Server refuses a password that
// contains a part of the login's name (such as "api" for core_banking_api).
public static class TestLogins
{
    public const string CoreBankingMigrator = "core_banking_migrator";

    public const string CoreBankingApi = "core_banking_api";

    public const string ReconciliationMigrator = "reconciliation_migrator";

    public const string ReconciliationService = "reconciliation_service";

    public const string Keycloak = "keycloak";

    // Keycloak's database. Its name is fixed in init.sql, because nothing in the tests uses another one.
    public const string KeycloakDatabase = "keycloak";

    private static readonly Dictionary<string, string> Passwords = new()
    {
        [CoreBankingMigrator] = "Test_Ledger_Schema_2026!",
        [CoreBankingApi] = "Test_Ledger_Data_2026!",
        [ReconciliationMigrator] = "Test_Matching_Schema_2026!",
        [ReconciliationService] = "Test_Matching_Data_2026!",
        [Keycloak] = "Test_Identity_2026!",
    };

    // The variables of init.sql. The compose passes the databases CoreBanking and CoreBankingReconciliation.
    public static IReadOnlyDictionary<string, string> ScriptVariables(string ledgerDatabase, string reconciliationDatabase) =>
        new Dictionary<string, string>
        {
            ["LedgerDatabase"] = ledgerDatabase,
            ["ReconciliationDatabase"] = reconciliationDatabase,
            ["CoreBankingMigratorPassword"] = Passwords[CoreBankingMigrator],
            ["CoreBankingApiPassword"] = Passwords[CoreBankingApi],
            ["ReconciliationMigratorPassword"] = Passwords[ReconciliationMigrator],
            ["ReconciliationServicePassword"] = Passwords[ReconciliationService],
            ["KeycloakPassword"] = Passwords[Keycloak],
        };

    // The container's admin connection string, pointed at one database with one of the logins above.
    public static string ConnectionString(string adminConnectionString, string database, string login) =>
        new SqlConnectionStringBuilder(adminConnectionString)
        {
            InitialCatalog = database,
            UserID = login,
            Password = Passwords[login],
        }.ConnectionString;
}

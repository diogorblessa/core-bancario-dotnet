using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreBanking.Ledger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLedgerWriterRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // What the API's login may do: it joins this role in db/init/init.sql. Granted here, with the schema, so the
            // same migration holds wherever the logins are other. Data only, no DDL; and a booked entry is never changed
            // or deleted, a reversal books another one, so DENY wins over the schema's GRANT on those two tables.
            migrationBuilder.Sql(
                "IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'ledger_writer') CREATE ROLE [ledger_writer];");
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[ledger] TO [ledger_writer];");
            migrationBuilder.Sql("DENY UPDATE, DELETE ON [ledger].[JournalEntries] TO [ledger_writer];");
            migrationBuilder.Sql("DENY UPDATE, DELETE ON [ledger].[Postings] TO [ledger_writer];");

            // The migrator's record of the migrations it applied sits in the schema too, but it is not data.
            migrationBuilder.Sql("DENY INSERT, UPDATE, DELETE ON [ledger].[__EFMigrationsHistory] TO [ledger_writer];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // REVOKE removes both the GRANT and the DENY. The role stays: its members come from the init script.
            migrationBuilder.Sql("REVOKE INSERT, UPDATE, DELETE ON [ledger].[__EFMigrationsHistory] FROM [ledger_writer];");
            migrationBuilder.Sql("REVOKE UPDATE, DELETE ON [ledger].[Postings] FROM [ledger_writer];");
            migrationBuilder.Sql("REVOKE UPDATE, DELETE ON [ledger].[JournalEntries] FROM [ledger_writer];");
            migrationBuilder.Sql("REVOKE SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[ledger] FROM [ledger_writer];");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreBanking.Reconciliation.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReconciliationWriterRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // What the service's login may do: it joins this role in db/init/init.sql. Granted here, with the schema, so
            // the same migration holds wherever the logins are other. Data only, no DDL. DELETE stays: a statement sent
            // again replaces the date's previous result.
            migrationBuilder.Sql(
                "IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'reconciliation_writer') CREATE ROLE [reconciliation_writer];");
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[reconciliation] TO [reconciliation_writer];");

            // The migrator's record of the migrations it applied sits in the schema too, but it is not data.
            migrationBuilder.Sql(
                "DENY INSERT, UPDATE, DELETE ON [reconciliation].[__EFMigrationsHistory] TO [reconciliation_writer];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // REVOKE removes both the GRANT and the DENY. The role stays: its members come from the init script.
            migrationBuilder.Sql(
                "REVOKE INSERT, UPDATE, DELETE ON [reconciliation].[__EFMigrationsHistory] FROM [reconciliation_writer];");
            migrationBuilder.Sql("REVOKE SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[reconciliation] FROM [reconciliation_writer];");
        }
    }
}

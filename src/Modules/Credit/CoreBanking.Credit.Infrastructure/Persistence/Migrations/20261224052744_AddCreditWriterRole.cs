using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreBanking.Credit.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCreditWriterRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // What the API's login may do in the credit schema: it joins this role in db/init/init.sql. Granted here,
            // with the schema, so the same migration holds wherever the logins are other. Data only, no DDL.
            migrationBuilder.Sql(
                "IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'credit_writer') CREATE ROLE [credit_writer];");
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[credit] TO [credit_writer];");

            // The migrator's record of the migrations it applied sits in the schema too, but it is not data.
            migrationBuilder.Sql("DENY INSERT, UPDATE, DELETE ON [credit].[__EFMigrationsHistory] TO [credit_writer];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // REVOKE removes both the GRANT and the DENY. The role stays: its members come from the init script.
            migrationBuilder.Sql("REVOKE INSERT, UPDATE, DELETE ON [credit].[__EFMigrationsHistory] FROM [credit_writer];");
            migrationBuilder.Sql("REVOKE SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[credit] FROM [credit_writer];");
        }
    }
}

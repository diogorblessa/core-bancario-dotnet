using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreBanking.Ledger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIntegrityChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_Postings_Amount_Positive",
                schema: "ledger",
                table: "Postings",
                sql: "[Amount] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Postings_Side",
                schema: "ledger",
                table: "Postings",
                sql: "[Side] COLLATE Latin1_General_100_BIN2 IN ('Debit', 'Credit') AND DATALENGTH([Side]) = LEN([Side])");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Accounts_CustomerBalance_NonNegative",
                schema: "ledger",
                table: "Accounts",
                sql: "[CustomerId] IS NULL OR [CurrentBalance] >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Postings_Amount_Positive",
                schema: "ledger",
                table: "Postings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Postings_Side",
                schema: "ledger",
                table: "Postings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Accounts_CustomerBalance_NonNegative",
                schema: "ledger",
                table: "Accounts");
        }
    }
}

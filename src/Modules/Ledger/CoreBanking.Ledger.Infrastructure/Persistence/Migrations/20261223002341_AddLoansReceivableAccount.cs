using System;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreBanking.Ledger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLoansReceivableAccount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                schema: "ledger",
                table: "Accounts",
                columns: new[] { "Id", "Code", "CurrentBalance", "CustomerId", "Name", "Nature", "Status", "Type" },
                values: new object[] { new Guid("00000000-0000-0000-0000-000000000161"), "1.6.1", 0m, null, "Empréstimos a receber", "Asset", "Active", "Internal" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "ledger",
                table: "Accounts",
                keyColumn: "Id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000161"));
        }
    }
}

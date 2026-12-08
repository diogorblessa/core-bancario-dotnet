using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreBanking.Ledger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCalendarFirstPeriod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FirstPeriod",
                schema: "ledger",
                table: "AccountingCalendar",
                type: "varchar(7)",
                unicode: false,
                maxLength: 7,
                nullable: false,
                defaultValue: "");

            migrationBuilder.UpdateData(
                schema: "ledger",
                table: "AccountingCalendar",
                keyColumn: "Id",
                keyValue: 1,
                column: "FirstPeriod",
                value: "2026-01");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FirstPeriod",
                schema: "ledger",
                table: "AccountingCalendar");
        }
    }
}

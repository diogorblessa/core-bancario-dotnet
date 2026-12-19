using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreBanking.Reconciliation.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReconcileByReference : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_ReconciliationResults",
                schema: "reconciliation",
                table: "ReconciliationResults");

            migrationBuilder.DropIndex(
                name: "IX_LedgerItems_BookingDate",
                schema: "reconciliation",
                table: "LedgerItems");

            migrationBuilder.AlterColumn<string>(
                name: "ExternalReference",
                schema: "reconciliation",
                table: "StatementLines",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                collation: "Latin1_General_100_BIN2",
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<string>(
                name: "ExternalReference",
                schema: "reconciliation",
                table: "ReconciliationResults",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                collation: "Latin1_General_100_BIN2",
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<string>(
                name: "ExternalReference",
                schema: "reconciliation",
                table: "LedgerItems",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                collation: "Latin1_General_100_BIN2",
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);

            migrationBuilder.AddPrimaryKey(
                name: "PK_ReconciliationResults",
                schema: "reconciliation",
                table: "ReconciliationResults",
                columns: new[] { "Date", "ExternalReference", "Position" });

            migrationBuilder.CreateIndex(
                name: "IX_StatementLines_StatementDate_ExternalReference",
                schema: "reconciliation",
                table: "StatementLines",
                columns: new[] { "StatementDate", "ExternalReference" });

            migrationBuilder.CreateIndex(
                name: "IX_LedgerItems_BookingDate_ExternalReference",
                schema: "reconciliation",
                table: "LedgerItems",
                columns: new[] { "BookingDate", "ExternalReference" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_StatementLines_StatementDate_ExternalReference",
                schema: "reconciliation",
                table: "StatementLines");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ReconciliationResults",
                schema: "reconciliation",
                table: "ReconciliationResults");

            migrationBuilder.DropIndex(
                name: "IX_LedgerItems_BookingDate_ExternalReference",
                schema: "reconciliation",
                table: "LedgerItems");

            migrationBuilder.AlterColumn<string>(
                name: "ExternalReference",
                schema: "reconciliation",
                table: "StatementLines",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100,
                oldCollation: "Latin1_General_100_BIN2");

            migrationBuilder.AlterColumn<string>(
                name: "ExternalReference",
                schema: "reconciliation",
                table: "ReconciliationResults",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100,
                oldCollation: "Latin1_General_100_BIN2");

            migrationBuilder.AlterColumn<string>(
                name: "ExternalReference",
                schema: "reconciliation",
                table: "LedgerItems",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100,
                oldCollation: "Latin1_General_100_BIN2");

            migrationBuilder.AddPrimaryKey(
                name: "PK_ReconciliationResults",
                schema: "reconciliation",
                table: "ReconciliationResults",
                columns: new[] { "Date", "Position" });

            migrationBuilder.CreateIndex(
                name: "IX_LedgerItems_BookingDate",
                schema: "reconciliation",
                table: "LedgerItems",
                column: "BookingDate");
        }
    }
}

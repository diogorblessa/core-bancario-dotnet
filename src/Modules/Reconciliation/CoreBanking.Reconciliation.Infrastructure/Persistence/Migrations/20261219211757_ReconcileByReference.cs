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

            // Rows written before LedgerItem trimmed its reference can hold "PIX-1 ". SQL Server ignores trailing spaces
            // when it compares strings, the Reconciler does not, so the old row and a new "PIX-1" would be two groups
            // with the same key. Trimmed like string.Trim() does for the usual whitespace. The old positions are unique
            // per date, so the trimmed rows still fit the new key; their results are refreshed by the next upload.
            migrationBuilder.Sql(
                """
                UPDATE reconciliation.LedgerItems
                SET ExternalReference = TRIM(NCHAR(32) + NCHAR(9) + NCHAR(10) + NCHAR(13) + NCHAR(160) FROM ExternalReference)
                WHERE DATALENGTH(ExternalReference)
                    <> DATALENGTH(TRIM(NCHAR(32) + NCHAR(9) + NCHAR(10) + NCHAR(13) + NCHAR(160) FROM ExternalReference));

                UPDATE reconciliation.ReconciliationResults
                SET ExternalReference = TRIM(NCHAR(32) + NCHAR(9) + NCHAR(10) + NCHAR(13) + NCHAR(160) FROM ExternalReference)
                WHERE DATALENGTH(ExternalReference)
                    <> DATALENGTH(TRIM(NCHAR(32) + NCHAR(9) + NCHAR(10) + NCHAR(13) + NCHAR(160) FROM ExternalReference));
                """);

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

            // Positions count inside each reference, so two references of a date both start at 0. The old key is
            // (date, position): number them again across the date, in the order a read returns them.
            migrationBuilder.Sql(
                """
                WITH Numbered AS (
                    SELECT Position, ROW_NUMBER() OVER (PARTITION BY Date ORDER BY ExternalReference, Position) - 1 AS NewPosition
                    FROM reconciliation.ReconciliationResults)
                UPDATE Numbered SET Position = NewPosition;
                """);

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

using System;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreBanking.Reconciliation.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialReconciliationSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "reconciliation");

            migrationBuilder.CreateTable(
                name: "LedgerItems",
                schema: "reconciliation",
                columns: table => new
                {
                    JournalEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExternalReference = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    BookingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(19,2)", precision: 19, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LedgerItems", x => x.JournalEntryId)
                        .Annotation("SqlServer:Clustered", false);
                });

            migrationBuilder.CreateTable(
                name: "ProcessedMessages",
                schema: "reconciliation",
                columns: table => new
                {
                    MessageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProcessedMessages", x => x.MessageId)
                        .Annotation("SqlServer:Clustered", false);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LedgerItems_BookingDate",
                schema: "reconciliation",
                table: "LedgerItems",
                column: "BookingDate");

            migrationBuilder.CreateIndex(
                name: "IX_ProcessedMessages_ProcessedAt",
                schema: "reconciliation",
                table: "ProcessedMessages",
                column: "ProcessedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LedgerItems",
                schema: "reconciliation");

            migrationBuilder.DropTable(
                name: "ProcessedMessages",
                schema: "reconciliation");
        }
    }
}

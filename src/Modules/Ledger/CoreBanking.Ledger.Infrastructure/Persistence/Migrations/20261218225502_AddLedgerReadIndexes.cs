using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreBanking.Ledger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLedgerReadIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Postings_AccountId",
                schema: "ledger",
                table: "Postings");

            migrationBuilder.CreateIndex(
                name: "IX_Postings_AccountId",
                schema: "ledger",
                table: "Postings",
                column: "AccountId")
                .Annotation("SqlServer:Include", new[] { "Id", "Side", "Amount", "JournalEntryId" });

            migrationBuilder.CreateIndex(
                name: "IX_JournalEntries_BookingDate",
                schema: "ledger",
                table: "JournalEntries",
                column: "BookingDate")
                .Annotation("SqlServer:Include", new[] { "Id", "RecordedAt", "ExternalReference" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Postings_AccountId",
                schema: "ledger",
                table: "Postings");

            migrationBuilder.DropIndex(
                name: "IX_JournalEntries_BookingDate",
                schema: "ledger",
                table: "JournalEntries");

            migrationBuilder.CreateIndex(
                name: "IX_Postings_AccountId",
                schema: "ledger",
                table: "Postings",
                column: "AccountId");
        }
    }
}

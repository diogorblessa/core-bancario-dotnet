using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreBanking.Ledger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PrepareOutboxForRelay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Attempts",
                schema: "ledger",
                table: "OutboxMessages",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "LastError",
                schema: "ledger",
                table: "OutboxMessages",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "Sequence",
                schema: "ledger",
                table: "OutboxMessages",
                type: "bigint",
                nullable: false,
                defaultValue: 0L)
                .Annotation("SqlServer:Identity", "1, 1");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_Pending",
                schema: "ledger",
                table: "OutboxMessages",
                column: "Sequence",
                filter: "[ProcessedAt] IS NULL");

            // Messages saved before this migration still carry the old, unversioned type.
            migrationBuilder.Sql(
                "UPDATE [ledger].[OutboxMessages] SET [Type] = 'ledger.journal_entry_posted.v1' WHERE [Type] = 'JournalEntryPosted';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE [ledger].[OutboxMessages] SET [Type] = 'JournalEntryPosted' WHERE [Type] = 'ledger.journal_entry_posted.v1';");

            migrationBuilder.DropIndex(
                name: "IX_OutboxMessages_Pending",
                schema: "ledger",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "Attempts",
                schema: "ledger",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "LastError",
                schema: "ledger",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "Sequence",
                schema: "ledger",
                table: "OutboxMessages");
        }
    }
}

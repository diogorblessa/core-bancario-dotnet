using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreBanking.Ledger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RestrictLedgerWriterDeletes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The API deletes one thing in the ledger, the expired idempotency keys. An account is closed and an entry is
            // reversed, so the DELETE on the whole schema (AddLedgerWriterRole) allowed more than the code ever does.
            migrationBuilder.Sql("REVOKE DELETE ON SCHEMA::[ledger] FROM [ledger_writer];");
            migrationBuilder.Sql("GRANT DELETE ON [ledger].[IdempotencyRecords] TO [ledger_writer];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("REVOKE DELETE ON [ledger].[IdempotencyRecords] FROM [ledger_writer];");
            migrationBuilder.Sql("GRANT DELETE ON SCHEMA::[ledger] TO [ledger_writer];");
        }
    }
}

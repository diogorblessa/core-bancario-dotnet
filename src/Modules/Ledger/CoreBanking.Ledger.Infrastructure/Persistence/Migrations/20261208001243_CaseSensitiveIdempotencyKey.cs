using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreBanking.Ledger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CaseSensitiveIdempotencyKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // SQL Server cannot change the collation of a primary key column: drop the key, alter, recreate it.
            migrationBuilder.DropPrimaryKey(
                name: "PK_IdempotencyRecords",
                schema: "ledger",
                table: "IdempotencyRecords");

            migrationBuilder.AlterColumn<string>(
                name: "Key",
                schema: "ledger",
                table: "IdempotencyRecords",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                collation: "Latin1_General_100_BIN2",
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);

            migrationBuilder.AddPrimaryKey(
                name: "PK_IdempotencyRecords",
                schema: "ledger",
                table: "IdempotencyRecords",
                column: "Key")
                .Annotation("SqlServer:Clustered", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Fails if two keys differ only in case: the case-insensitive key would see them as duplicates.
            migrationBuilder.DropPrimaryKey(
                name: "PK_IdempotencyRecords",
                schema: "ledger",
                table: "IdempotencyRecords");

            migrationBuilder.AlterColumn<string>(
                name: "Key",
                schema: "ledger",
                table: "IdempotencyRecords",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100,
                oldCollation: "Latin1_General_100_BIN2");

            migrationBuilder.AddPrimaryKey(
                name: "PK_IdempotencyRecords",
                schema: "ledger",
                table: "IdempotencyRecords",
                column: "Key")
                .Annotation("SqlServer:Clustered", false);
        }
    }
}

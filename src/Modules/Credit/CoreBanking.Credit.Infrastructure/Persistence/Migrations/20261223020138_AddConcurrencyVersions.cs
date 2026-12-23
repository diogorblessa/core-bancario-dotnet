using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreBanking.Credit.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddConcurrencyVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                schema: "credit",
                table: "LoanContracts",
                type: "rowversion",
                rowVersion: true,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                schema: "credit",
                table: "Installments",
                type: "rowversion",
                rowVersion: true,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RowVersion",
                schema: "credit",
                table: "LoanContracts");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                schema: "credit",
                table: "Installments");
        }
    }
}

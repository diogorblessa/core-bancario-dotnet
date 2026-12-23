using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreBanking.Credit.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRejectionCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RejectionCode",
                schema: "credit",
                table: "LoanContracts",
                type: "varchar(100)",
                unicode: false,
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RejectionCode",
                schema: "credit",
                table: "LoanContracts");
        }
    }
}

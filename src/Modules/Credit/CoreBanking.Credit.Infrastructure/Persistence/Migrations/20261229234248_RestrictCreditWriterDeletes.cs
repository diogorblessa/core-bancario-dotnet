using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoreBanking.Credit.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RestrictCreditWriterDeletes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A contract is settled or rejected, never deleted: the code has no DELETE in this schema.
            migrationBuilder.Sql("REVOKE DELETE ON SCHEMA::[credit] FROM [credit_writer];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("GRANT DELETE ON SCHEMA::[credit] TO [credit_writer];");
        }
    }
}

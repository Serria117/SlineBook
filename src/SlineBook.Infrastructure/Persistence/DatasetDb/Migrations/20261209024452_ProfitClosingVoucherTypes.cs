using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class ProfitClosingVoucherTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "code_sequence",
                columns: new[] { "entity_type", "next_number", "padding", "prefix" },
                values: new object[,]
                {
                    { "voucher.ProfitCarryForward", 1L, 5, "CL" },
                    { "voucher.ProfitClosing", 1L, 5, "KQ" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.ProfitCarryForward");

            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.ProfitClosing");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class Adjustments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "adjustment_kind",
                table: "voucher",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.InsertData(
                table: "code_sequence",
                columns: new[] { "entity_type", "next_number", "padding", "prefix" },
                values: new object[,]
                {
                    { "voucher.PurchaseAdjustment", 1L, 5, "GM" },
                    { "voucher.SalesAdjustment", 1L, 5, "GB" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.PurchaseAdjustment");

            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.SalesAdjustment");

            migrationBuilder.DropColumn(
                name: "adjustment_kind",
                table: "voucher");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class AddStockVouchers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_voucher_line_amount",
                table: "voucher_line");

            migrationBuilder.InsertData(
                table: "code_sequence",
                columns: new[] { "entity_type", "next_number", "padding", "prefix" },
                values: new object[,]
                {
                    { "voucher.StockIssue", 1L, 5, "PXK" },
                    { "voucher.StockReceipt", 1L, 5, "PNK" }
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_voucher_line_amount",
                table: "voucher_line",
                sql: "amount > 0 or (kind = 'StockIssue' and amount = 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // An older version cannot read the two voucher types, and their zero-amount lines break the old constraint:
            // stop before anything changes rather than delete vouchers.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM voucher WHERE type IN ('StockReceipt', 'StockIssue')) THEN
                        RAISE EXCEPTION 'Delete the stock receipt and issue vouchers before downgrading past AddStockVouchers.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_voucher_line_amount",
                table: "voucher_line");

            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.StockIssue");

            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.StockReceipt");

            migrationBuilder.AddCheckConstraint(
                name: "ck_voucher_line_amount",
                table: "voucher_line",
                sql: "amount > 0");
        }
    }
}

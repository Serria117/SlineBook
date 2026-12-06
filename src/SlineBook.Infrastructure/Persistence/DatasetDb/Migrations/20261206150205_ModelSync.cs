using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class ModelSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_voucher_line_vouchers_voucher_id",
                table: "voucher_line");

            migrationBuilder.AddForeignKey(
                name: "fk_voucher_line_voucher_voucher_id",
                table: "voucher_line",
                column: "voucher_id",
                principalTable: "voucher",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_voucher_line_voucher_voucher_id",
                table: "voucher_line");

            migrationBuilder.AddForeignKey(
                name: "fk_voucher_line_vouchers_voucher_id",
                table: "voucher_line",
                column: "voucher_id",
                principalTable: "voucher",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}

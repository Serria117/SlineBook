using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchaseReturnStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "source_line_id",
                table: "voucher_line",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "return_value",
                table: "stock_movement",
                type: "numeric(20,2)",
                precision: 20,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_voucher_line_source_line_id",
                table: "voucher_line",
                column: "source_line_id");

            migrationBuilder.AddForeignKey(
                name: "fk_voucher_line_voucher_line_source_line_id",
                table: "voucher_line",
                column: "source_line_id",
                principalTable: "voucher_line",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_voucher_line_voucher_line_source_line_id",
                table: "voucher_line");

            migrationBuilder.DropIndex(
                name: "ix_voucher_line_source_line_id",
                table: "voucher_line");

            migrationBuilder.DropColumn(
                name: "source_line_id",
                table: "voucher_line");

            migrationBuilder.DropColumn(
                name: "return_value",
                table: "stock_movement");
        }
    }
}

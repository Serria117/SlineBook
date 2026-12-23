using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class AddStockTransfer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_voucher_line_accounts",
                table: "voucher_line");

            migrationBuilder.DropCheckConstraint(
                name: "ck_voucher_line_amount",
                table: "voucher_line");

            migrationBuilder.AlterColumn<string>(
                name: "kind",
                table: "voucher_line",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldMaxLength: 10);

            migrationBuilder.AddColumn<Guid>(
                name: "to_warehouse_id",
                table: "voucher_line",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "transfer_movement_id",
                table: "stock_movement",
                type: "uuid",
                nullable: true);

            migrationBuilder.InsertData(
                table: "code_sequence",
                columns: new[] { "entity_type", "next_number", "padding", "prefix" },
                values: new object[] { "voucher.StockTransfer", 1L, 5, "PCK" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_voucher_line_accounts",
                table: "voucher_line",
                sql: "debit_account_id <> credit_account_id or kind = 'StockTransfer'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_voucher_line_amount",
                table: "voucher_line",
                sql: "amount > 0 or (kind in ('StockIssue', 'StockTransfer') and amount = 0)");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movement_transfer_movement_id",
                table: "stock_movement",
                column: "transfer_movement_id");

            migrationBuilder.AddForeignKey(
                name: "fk_stock_movement_stock_movement_transfer_movement_id",
                table: "stock_movement",
                column: "transfer_movement_id",
                principalTable: "stock_movement",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // An older version cannot read the voucher type, and its lines break the old constraints: stop before anything
            // changes rather than delete vouchers.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM voucher WHERE type = 'StockTransfer') THEN
                        RAISE EXCEPTION 'Delete the warehouse transfer vouchers before downgrading past AddStockTransfer.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_stock_movement_stock_movement_transfer_movement_id",
                table: "stock_movement");

            migrationBuilder.DropCheckConstraint(
                name: "ck_voucher_line_accounts",
                table: "voucher_line");

            migrationBuilder.DropCheckConstraint(
                name: "ck_voucher_line_amount",
                table: "voucher_line");

            migrationBuilder.DropIndex(
                name: "ix_stock_movement_transfer_movement_id",
                table: "stock_movement");

            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.StockTransfer");

            migrationBuilder.DropColumn(
                name: "to_warehouse_id",
                table: "voucher_line");

            migrationBuilder.DropColumn(
                name: "transfer_movement_id",
                table: "stock_movement");

            migrationBuilder.AlterColumn<string>(
                name: "kind",
                table: "voucher_line",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);

            migrationBuilder.AddCheckConstraint(
                name: "ck_voucher_line_accounts",
                table: "voucher_line",
                sql: "debit_account_id <> credit_account_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_voucher_line_amount",
                table: "voucher_line",
                sql: "amount > 0 or (kind = 'StockIssue' and amount = 0)");
        }
    }
}

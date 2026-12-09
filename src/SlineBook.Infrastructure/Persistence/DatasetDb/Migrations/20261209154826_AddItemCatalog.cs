using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class AddItemCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "quantity",
                table: "voucher_line",
                type: "numeric(20,4)",
                precision: 20,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "unit_name",
                table: "voucher_line",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "unit_price",
                table: "voucher_line",
                type: "numeric(20,4)",
                precision: 20,
                scale: 4,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "item",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    code_normalized = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    unit_id = table.Column<Guid>(type: "uuid", nullable: true),
                    purchase_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sales_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    default_vat_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    search_text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_item", x => x.id);
                    table.ForeignKey(
                        name: "fk_item_account_purchase_account_id",
                        column: x => x.purchase_account_id,
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_item_account_sales_account_id",
                        column: x => x.sales_account_id,
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_item_code_normalized",
                table: "item",
                column: "code_normalized",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_item_kind_is_active",
                table: "item",
                columns: new[] { "kind", "is_active" });

            migrationBuilder.CreateIndex(
                name: "ix_item_purchase_account_id",
                table: "item",
                column: "purchase_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_item_sales_account_id",
                table: "item",
                column: "sales_account_id");

            // Phase-1 goods lived in the generic catalog: move them to the item table, keeping their ids so voucher lines stay linked.
            migrationBuilder.Sql(
                """
                INSERT INTO item (id, code, code_normalized, name, kind, note, is_active, search_text, created_at, created_by, updated_at, updated_by)
                SELECT id, code, code_normalized, name, 'Goods', description, is_active, search_text, created_at, created_by, updated_at, updated_by
                FROM catalog_item WHERE catalog_type = 'items';
                DELETE FROM catalog_item WHERE catalog_type = 'items';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "item");

            migrationBuilder.DropColumn(
                name: "quantity",
                table: "voucher_line");

            migrationBuilder.DropColumn(
                name: "unit_name",
                table: "voucher_line");

            migrationBuilder.DropColumn(
                name: "unit_price",
                table: "voucher_line");
        }
    }
}

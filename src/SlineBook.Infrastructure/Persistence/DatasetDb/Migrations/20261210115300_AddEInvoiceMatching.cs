using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class AddEInvoiceMatching : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "einvoice_voucher",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    e_invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    voucher_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einvoice_voucher", x => x.id);
                    table.ForeignKey(
                        name: "fk_einvoice_voucher_einvoice_e_invoice_id",
                        column: x => x.e_invoice_id,
                        principalTable: "einvoice",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_einvoice_voucher_vouchers_voucher_id",
                        column: x => x.voucher_id,
                        principalTable: "voucher",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "item_mapping",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    key_kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    key = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    unit_key = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit_factor = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    last_item_name = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_item_mapping", x => x.id);
                    table.ForeignKey(
                        name: "fk_item_mapping_account_account_id",
                        column: x => x.account_id,
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_item_mapping_item_item_id",
                        column: x => x.item_id,
                        principalTable: "item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_item_mapping_partner_partner_id",
                        column: x => x.partner_id,
                        principalTable: "partner",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "partner_import_default",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    seller_tax_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: true),
                    collapse = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_partner_import_default", x => x.id);
                    table.ForeignKey(
                        name: "fk_partner_import_default_account_account_id",
                        column: x => x.account_id,
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_partner_import_default_catalog_item_warehouse_id",
                        column: x => x.warehouse_id,
                        principalTable: "catalog_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_partner_import_default_partner_partner_id",
                        column: x => x.partner_id,
                        principalTable: "partner",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_einvoice_voucher_e_invoice_id_voucher_id",
                table: "einvoice_voucher",
                columns: new[] { "e_invoice_id", "voucher_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_einvoice_voucher_voucher_id",
                table: "einvoice_voucher",
                column: "voucher_id");

            migrationBuilder.CreateIndex(
                name: "ix_item_mapping_account_id",
                table: "item_mapping",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "ix_item_mapping_item_id",
                table: "item_mapping",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "ix_item_mapping_partner_id_direction_key_kind_key_unit_key",
                table: "item_mapping",
                columns: new[] { "partner_id", "direction", "key_kind", "key", "unit_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_partner_import_default_account_id",
                table: "partner_import_default",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "ix_partner_import_default_direction_seller_tax_code",
                table: "partner_import_default",
                columns: new[] { "direction", "seller_tax_code" });

            migrationBuilder.CreateIndex(
                name: "ix_partner_import_default_partner_id_direction",
                table: "partner_import_default",
                columns: new[] { "partner_id", "direction" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_partner_import_default_warehouse_id",
                table: "partner_import_default",
                column: "warehouse_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "einvoice_voucher");

            migrationBuilder.DropTable(
                name: "item_mapping");

            migrationBuilder.DropTable(
                name: "partner_import_default");
        }
    }
}

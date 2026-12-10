using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class AddEInvoiceInboxAndVatCategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "category",
                table: "vat_line",
                type: "character varying(15)",
                maxLength: 15,
                nullable: false,
                defaultValue: "Rate");

            migrationBuilder.CreateTable(
                name: "einvoice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    seller_tax_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    template_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    series = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    invoice_no = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    invoice_date = table.Column<DateOnly>(type: "date", nullable: false),
                    seller_name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    seller_address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    buyer_tax_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    buyer_name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    tax_authority_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    xml_version = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    exchange_rate = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    payment_method_text = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    total_before_tax = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    total_tax = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    total_fee = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    relation = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    related_template_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    related_series = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    related_invoice_no = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    issues = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    search_text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einvoice", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "einvoice_file",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    e_invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einvoice_file", x => x.id);
                    table.ForeignKey(
                        name: "fk_einvoice_file_einvoice_e_invoice_id",
                        column: x => x.e_invoice_id,
                        principalTable: "einvoice",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "einvoice_line",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    e_invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    nature = table.Column<int>(type: "integer", nullable: true),
                    seller_item_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    item_name = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    unit_name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(24,8)", precision: 24, scale: 8, nullable: true),
                    unit_price = table.Column<decimal>(type: "numeric(24,8)", precision: 24, scale: 8, nullable: true),
                    discount_rate = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: true),
                    discount_amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    vat_rate_text = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einvoice_line", x => x.id);
                    table.ForeignKey(
                        name: "fk_einvoice_line_einvoice_e_invoice_id",
                        column: x => x.e_invoice_id,
                        principalTable: "einvoice",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "einvoice_tax",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    e_invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    vat_rate_text = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einvoice_tax", x => x.id);
                    table.ForeignKey(
                        name: "fk_einvoice_tax_einvoice_e_invoice_id",
                        column: x => x.e_invoice_id,
                        principalTable: "einvoice",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_vat_line_category",
                table: "vat_line",
                sql: "category = 'Rate' or (vat_rate_percent = 0 and vat_amount = 0)");

            migrationBuilder.CreateIndex(
                name: "ix_einvoice_direction_invoice_date",
                table: "einvoice",
                columns: new[] { "direction", "invoice_date" });

            migrationBuilder.CreateIndex(
                name: "ix_einvoice_direction_seller_tax_code_template_code_series_inv",
                table: "einvoice",
                columns: new[] { "direction", "seller_tax_code", "template_code", "series", "invoice_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_einvoice_file_e_invoice_id",
                table: "einvoice_file",
                column: "e_invoice_id");

            migrationBuilder.CreateIndex(
                name: "ix_einvoice_line_e_invoice_id",
                table: "einvoice_line",
                column: "e_invoice_id");

            migrationBuilder.CreateIndex(
                name: "ix_einvoice_tax_e_invoice_id",
                table: "einvoice_tax",
                column: "e_invoice_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "einvoice_file");

            migrationBuilder.DropTable(
                name: "einvoice_line");

            migrationBuilder.DropTable(
                name: "einvoice_tax");

            migrationBuilder.DropTable(
                name: "einvoice");

            migrationBuilder.DropCheckConstraint(
                name: "ck_vat_line_category",
                table: "vat_line");

            migrationBuilder.DropColumn(
                name: "category",
                table: "vat_line");
        }
    }
}

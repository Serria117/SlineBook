using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class VatLines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "vat_line_id",
                table: "voucher_line",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "vat_line",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    voucher_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    invoice_series = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    invoice_no = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    invoice_date = table.Column<DateOnly>(type: "date", nullable: true),
                    partner_tax_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    goods_amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    vat_rate_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    vat_amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    is_vat_amount_manual = table.Column<bool>(type: "boolean", nullable: false),
                    is_deductible = table.Column<bool>(type: "boolean", nullable: false),
                    filing_period_start = table.Column<DateOnly>(type: "date", nullable: true),
                    direct_rate_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vat_line", x => x.id);
                    table.CheckConstraint("ck_vat_line_amounts", "goods_amount >= 0 and vat_amount >= 0");
                    table.CheckConstraint("ck_vat_line_rate", "vat_rate_percent >= 0 and vat_rate_percent <= 100");
                    table.ForeignKey(
                        name: "fk_vat_line_vat_direct_rate_direct_rate_id",
                        column: x => x.direct_rate_id,
                        principalTable: "vat_direct_rate",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_vat_line_voucher_voucher_id",
                        column: x => x.voucher_id,
                        principalTable: "voucher",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_voucher_line_vat_line_id",
                table: "voucher_line",
                column: "vat_line_id");

            migrationBuilder.CreateIndex(
                name: "ix_vat_line_direct_rate_id",
                table: "vat_line",
                column: "direct_rate_id");

            migrationBuilder.CreateIndex(
                name: "ix_vat_line_direction_filing_period_start",
                table: "vat_line",
                columns: new[] { "direction", "filing_period_start" });

            migrationBuilder.CreateIndex(
                name: "ix_vat_line_voucher_id_line_no",
                table: "vat_line",
                columns: new[] { "voucher_id", "line_no" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_voucher_line_vat_lines_vat_line_id",
                table: "voucher_line",
                column: "vat_line_id",
                principalTable: "vat_line",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_voucher_line_vat_lines_vat_line_id",
                table: "voucher_line");

            migrationBuilder.DropTable(
                name: "vat_line");

            migrationBuilder.DropIndex(
                name: "ix_voucher_line_vat_line_id",
                table: "voucher_line");

            migrationBuilder.DropColumn(
                name: "vat_line_id",
                table: "voucher_line");
        }
    }
}

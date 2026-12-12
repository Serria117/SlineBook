using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class AddPortalPendingInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_retry",
                table: "portal_fetch_run",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "portal_pending_invoice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    is_cash_register = table.Column<bool>(type: "boolean", nullable: false),
                    seller_tax_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    template_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    series = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    invoice_no = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    needs_detail = table.Column<bool>(type: "boolean", nullable: false),
                    needs_xml = table.Column<bool>(type: "boolean", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    last_status = table.Column<int>(type: "integer", nullable: true),
                    first_failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_portal_pending_invoice", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_portal_pending_invoice_key",
                table: "portal_pending_invoice",
                columns: new[] { "direction", "is_cash_register", "seller_tax_code", "template_code", "series", "invoice_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_portal_pending_invoice_last_failed_at",
                table: "portal_pending_invoice",
                column: "last_failed_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "portal_pending_invoice");

            migrationBuilder.DropColumn(
                name: "is_retry",
                table: "portal_fetch_run");
        }
    }
}

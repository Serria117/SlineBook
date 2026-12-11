using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class AddEInvoicePortalSources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kind",
                table: "einvoice_file",
                type: "character varying(15)",
                maxLength: 15,
                nullable: false,
                defaultValue: "Xml");

            migrationBuilder.AddColumn<string>(
                name: "source_kind",
                table: "einvoice",
                type: "character varying(15)",
                maxLength: 15,
                nullable: false,
                defaultValue: "Spreadsheet");

            // Before this version a file could only be the original XML, so those invoices were read from XML.
            migrationBuilder.Sql(
                """
                update einvoice
                   set source_kind = 'Xml'
                 where exists (select 1 from einvoice_file f where f.e_invoice_id = einvoice.id);
                """);

            migrationBuilder.CreateTable(
                name: "portal_fetch_run",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_date = table.Column<DateOnly>(type: "date", nullable: false),
                    to_date = table.Column<DateOnly>(type: "date", nullable: false),
                    include_purchase = table.Column<bool>(type: "boolean", nullable: false),
                    include_sold = table.Column<bool>(type: "boolean", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    outcome = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    queried = table.Column<int>(type: "integer", nullable: false),
                    imported = table.Column<int>(type: "integer", nullable: false),
                    duplicates = table.Column<int>(type: "integer", nullable: false),
                    rejected = table.Column<int>(type: "integer", nullable: false),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_portal_fetch_run", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_einvoice_file_portal_json",
                table: "einvoice_file",
                columns: new[] { "e_invoice_id", "kind" },
                unique: true,
                filter: "kind = 'PortalJson'");

            migrationBuilder.CreateIndex(
                name: "ix_portal_fetch_run_started_at",
                table: "portal_fetch_run",
                column: "started_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "portal_fetch_run");

            migrationBuilder.DropIndex(
                name: "ix_einvoice_file_portal_json",
                table: "einvoice_file");

            migrationBuilder.DropColumn(
                name: "kind",
                table: "einvoice_file");

            migrationBuilder.DropColumn(
                name: "source_kind",
                table: "einvoice");
        }
    }
}

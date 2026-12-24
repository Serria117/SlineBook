using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class AddInvoiceStoreSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "store_deleted_at",
                table: "einvoice",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "invoice_store_state",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    server_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    owner_mst = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    next_seq = table.Column<long>(type: "bigint", nullable: false),
                    accounting_start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    last_synced_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoice_store_state", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_store_state_server_url_owner_mst",
                table: "invoice_store_state",
                columns: new[] { "server_url", "owner_mst" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "invoice_store_state");

            migrationBuilder.DropColumn(
                name: "store_deleted_at",
                table: "einvoice");
        }
    }
}

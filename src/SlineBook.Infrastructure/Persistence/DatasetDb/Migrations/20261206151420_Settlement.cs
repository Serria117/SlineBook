using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class Settlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "ref_date",
                table: "ledger_entry",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ref_number",
                table: "ledger_entry",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "settlement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    increase_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decrease_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    settled_on = table.Column<DateOnly>(type: "date", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_settlement", x => x.id);
                    table.CheckConstraint("ck_settlement_amount", "amount > 0");
                    table.ForeignKey(
                        name: "fk_settlement_account_account_id",
                        column: x => x.account_id,
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_settlement_ledger_entry_decrease_entry_id",
                        column: x => x.decrease_entry_id,
                        principalTable: "ledger_entry",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_settlement_ledger_entry_increase_entry_id",
                        column: x => x.increase_entry_id,
                        principalTable: "ledger_entry",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_settlement_partner_partner_id",
                        column: x => x.partner_id,
                        principalTable: "partner",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_settlement_account_id",
                table: "settlement",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "ix_settlement_decrease_entry_id",
                table: "settlement",
                column: "decrease_entry_id");

            migrationBuilder.CreateIndex(
                name: "ix_settlement_increase_entry_id",
                table: "settlement",
                column: "increase_entry_id");

            migrationBuilder.CreateIndex(
                name: "ix_settlement_partner_id_account_id",
                table: "settlement",
                columns: new[] { "partner_id", "account_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "settlement");

            migrationBuilder.DropColumn(
                name: "ref_date",
                table: "ledger_entry");

            migrationBuilder.DropColumn(
                name: "ref_number",
                table: "ledger_entry");
        }
    }
}

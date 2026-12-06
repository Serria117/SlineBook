using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class LedgerFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bank_account",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    code_normalized = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    account_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    account_holder = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    bank_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    bank_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    branch = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    gl_account_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("pk_bank_account", x => x.id);
                    table.ForeignKey(
                        name: "fk_bank_account_account_gl_account_id",
                        column: x => x.gl_account_id,
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "posting_role_override",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_posting_role_override", x => x.id);
                    table.ForeignKey(
                        name: "fk_posting_role_override_account_account_id",
                        column: x => x.account_id,
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "voucher",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    voucher_date = table.Column<DateOnly>(type: "date", nullable: false),
                    posting_date = table.Column<DateOnly>(type: "date", nullable: false),
                    invoice_date = table.Column<DateOnly>(type: "date", nullable: true),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    payment_method = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    bank_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    payment_amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    parent_voucher_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_auto_generated = table.Column<bool>(type: "boolean", nullable: false),
                    currency_code = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    exchange_rate = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    posted_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    search_text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_voucher", x => x.id);
                    table.CheckConstraint("ck_voucher_amounts", "total_amount >= 0 and payment_amount >= 0");
                    table.CheckConstraint("ck_voucher_currency", "currency_code = 'VND' and exchange_rate = 1");
                    table.ForeignKey(
                        name: "fk_voucher_bank_account_bank_account_id",
                        column: x => x.bank_account_id,
                        principalTable: "bank_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_voucher_partner_partner_id",
                        column: x => x.partner_id,
                        principalTable: "partner",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_voucher_voucher_parent_voucher_id",
                        column: x => x.parent_voucher_id,
                        principalTable: "voucher",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "voucher_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    voucher_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    action = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    summary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_voucher_history", x => x.id);
                    table.ForeignKey(
                        name: "fk_voucher_history_voucher_voucher_id",
                        column: x => x.voucher_id,
                        principalTable: "voucher",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "voucher_line",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    voucher_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    debit_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credit_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: true),
                    item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cost_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    debit_bank_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    credit_bank_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_voucher_line", x => x.id);
                    table.CheckConstraint("ck_voucher_line_accounts", "debit_account_id <> credit_account_id");
                    table.CheckConstraint("ck_voucher_line_amount", "amount > 0");
                    table.ForeignKey(
                        name: "fk_voucher_line_account_credit_account_id",
                        column: x => x.credit_account_id,
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_voucher_line_account_debit_account_id",
                        column: x => x.debit_account_id,
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_voucher_line_bank_account_credit_bank_account_id",
                        column: x => x.credit_bank_account_id,
                        principalTable: "bank_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_voucher_line_bank_account_debit_bank_account_id",
                        column: x => x.debit_bank_account_id,
                        principalTable: "bank_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_voucher_line_partner_partner_id",
                        column: x => x.partner_id,
                        principalTable: "partner",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_voucher_line_vouchers_voucher_id",
                        column: x => x.voucher_id,
                        principalTable: "voucher",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ledger_entry",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    voucher_id = table.Column<Guid>(type: "uuid", nullable: false),
                    voucher_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    posting_date = table.Column<DateOnly>(type: "date", nullable: false),
                    side = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    counter_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bank_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_opening = table.Column<bool>(type: "boolean", nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ledger_entry", x => x.id);
                    table.CheckConstraint("ck_ledger_entry_amount", "amount > 0");
                    table.CheckConstraint("ck_ledger_entry_counter", "is_opening or counter_account_id is not null");
                    table.ForeignKey(
                        name: "fk_ledger_entry_account_account_id",
                        column: x => x.account_id,
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ledger_entry_account_counter_account_id",
                        column: x => x.counter_account_id,
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ledger_entry_bank_account_bank_account_id",
                        column: x => x.bank_account_id,
                        principalTable: "bank_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ledger_entry_partner_partner_id",
                        column: x => x.partner_id,
                        principalTable: "partner",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ledger_entry_voucher_line_voucher_line_id",
                        column: x => x.voucher_line_id,
                        principalTable: "voucher_line",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_ledger_entry_voucher_voucher_id",
                        column: x => x.voucher_id,
                        principalTable: "voucher",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "code_sequence",
                columns: new[] { "entity_type", "next_number", "padding", "prefix" },
                values: new object[,]
                {
                    { "voucher.BankCredit", 1L, 5, "BC" },
                    { "voucher.BankDebit", 1L, 5, "BN" },
                    { "voucher.CashPayment", 1L, 5, "PC" },
                    { "voucher.CashReceipt", 1L, 5, "PT" },
                    { "voucher.General", 1L, 5, "NK" },
                    { "voucher.Offset", 1L, 5, "BT" },
                    { "voucher.Opening", 1L, 5, "DK" },
                    { "voucher.PurchaseInvoice", 1L, 5, "MH" },
                    { "voucher.SalesInvoice", 1L, 5, "BH" },
                    { "voucher.VatClosing", 1L, 5, "KC" },
                    { "voucher.VatDirectClosing", 1L, 5, "TD" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_bank_account_code_normalized",
                table: "bank_account",
                column: "code_normalized",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_bank_account_gl_account_id",
                table: "bank_account",
                column: "gl_account_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ledger_entry_account_id_posting_date",
                table: "ledger_entry",
                columns: new[] { "account_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_ledger_entry_bank_account_id_posting_date",
                table: "ledger_entry",
                columns: new[] { "bank_account_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_ledger_entry_counter_account_id",
                table: "ledger_entry",
                column: "counter_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_ledger_entry_partner_id_account_id",
                table: "ledger_entry",
                columns: new[] { "partner_id", "account_id" });

            migrationBuilder.CreateIndex(
                name: "ix_ledger_entry_voucher_id",
                table: "ledger_entry",
                column: "voucher_id");

            migrationBuilder.CreateIndex(
                name: "ix_ledger_entry_voucher_line_id",
                table: "ledger_entry",
                column: "voucher_line_id");

            migrationBuilder.CreateIndex(
                name: "ix_posting_role_override_account_id",
                table: "posting_role_override",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "ix_posting_role_override_role_effective_from",
                table: "posting_role_override",
                columns: new[] { "role", "effective_from" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_voucher_bank_account_id",
                table: "voucher",
                column: "bank_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_voucher_parent_voucher_id",
                table: "voucher",
                column: "parent_voucher_id");

            migrationBuilder.CreateIndex(
                name: "ix_voucher_partner_id",
                table: "voucher",
                column: "partner_id");

            migrationBuilder.CreateIndex(
                name: "ix_voucher_posting_date",
                table: "voucher",
                column: "posting_date");

            migrationBuilder.CreateIndex(
                name: "ix_voucher_status_posting_date",
                table: "voucher",
                columns: new[] { "status", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_voucher_type_number",
                table: "voucher",
                columns: new[] { "type", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_voucher_history_voucher_id_at",
                table: "voucher_history",
                columns: new[] { "voucher_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_voucher_line_credit_account_id",
                table: "voucher_line",
                column: "credit_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_voucher_line_credit_bank_account_id",
                table: "voucher_line",
                column: "credit_bank_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_voucher_line_debit_account_id",
                table: "voucher_line",
                column: "debit_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_voucher_line_debit_bank_account_id",
                table: "voucher_line",
                column: "debit_bank_account_id");

            migrationBuilder.CreateIndex(
                name: "ix_voucher_line_partner_id",
                table: "voucher_line",
                column: "partner_id");

            migrationBuilder.CreateIndex(
                name: "ix_voucher_line_voucher_id_line_no",
                table: "voucher_line",
                columns: new[] { "voucher_id", "line_no" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ledger_entry");

            migrationBuilder.DropTable(
                name: "posting_role_override");

            migrationBuilder.DropTable(
                name: "voucher_history");

            migrationBuilder.DropTable(
                name: "voucher_line");

            migrationBuilder.DropTable(
                name: "voucher");

            migrationBuilder.DropTable(
                name: "bank_account");

            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.BankCredit");

            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.BankDebit");

            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.CashPayment");

            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.CashReceipt");

            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.General");

            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.Offset");

            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.Opening");

            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.PurchaseInvoice");

            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.SalesInvoice");

            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.VatClosing");

            migrationBuilder.DeleteData(
                table: "code_sequence",
                keyColumn: "entity_type",
                keyValue: "voucher.VatDirectClosing");
        }
    }
}

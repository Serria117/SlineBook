using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchaseKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "purchase_kind",
                table: "voucher",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            // Vouchers saved before the kind existed (owner decision 2026-12-09): services when every main line debits a
            // services account (same roots as PurchaseDebitAccounts.Services), goods otherwise.
            migrationBuilder.Sql("""
                UPDATE voucher v
                SET purchase_kind = CASE
                    WHEN EXISTS (SELECT 1 FROM voucher_line l WHERE l.voucher_id = v.id AND l.kind = 'Main')
                         AND NOT EXISTS (
                             SELECT 1 FROM voucher_line l JOIN account a ON a.id = l.debit_account_id
                             WHERE l.voucher_id = v.id AND l.kind = 'Main'
                               AND a.number !~ '^(154|242|621|623|627|641|642|811)')
                    THEN 'Services' ELSE 'Goods' END
                WHERE v.type = 'PurchaseInvoice';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "purchase_kind",
                table: "voucher");
        }
    }
}

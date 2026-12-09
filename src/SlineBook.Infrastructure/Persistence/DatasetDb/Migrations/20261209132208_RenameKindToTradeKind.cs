using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class RenameKindToTradeKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "purchase_kind",
                table: "voucher",
                newName: "trade_kind");

            // Sales invoices saved before the kind existed (owner decision 2026-12-09): services when every main line
            // credits 5113, goods otherwise (same rule as SalesCreditAccounts.Infer).
            migrationBuilder.Sql("""
                UPDATE voucher v
                SET trade_kind = CASE
                    WHEN EXISTS (SELECT 1 FROM voucher_line l WHERE l.voucher_id = v.id AND l.kind = 'Main')
                         AND NOT EXISTS (
                             SELECT 1 FROM voucher_line l JOIN account a ON a.id = l.credit_account_id
                             WHERE l.voucher_id = v.id AND l.kind = 'Main' AND a.number !~ '^5113')
                    THEN 'Services' ELSE 'Goods' END
                WHERE v.type = 'SalesInvoice';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "trade_kind",
                table: "voucher",
                newName: "purchase_kind");
        }
    }
}

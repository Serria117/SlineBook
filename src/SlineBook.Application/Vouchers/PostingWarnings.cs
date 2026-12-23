using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Persistence;
using SlineBook.Domain.Policies;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Application.Vouchers;

/// <summary>
/// Things that are allowed but often a mistake, shown before posting for the user to confirm (ADR-069): an invoice
/// without VAT lines, goods sold or returned without going through a warehouse, and cash going below zero.
/// </summary>
internal static class PostingWarnings
{
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    /// <param name="voucher">The voucher about to be posted, with its lines.</param>
    /// <param name="payments">The receipts or payments generated for it, posted together with it.</param>
    public static async Task<IReadOnlyList<VoucherIssue>> CheckAsync(
        IDatasetDbContext db, Voucher voucher, IReadOnlyList<Voucher> payments, CancellationToken cancellationToken)
    {
        var warnings = new List<VoucherIssue>();
        if (voucher.Type is VoucherType.PurchaseInvoice or VoucherType.SalesInvoice)
        {
            var policies = await db.AccountingPolicies.AsNoTracking()
                .Where(p => p.Kind == PolicyKind.VatMethod || p.Kind == PolicyKind.InventorySystem)
                .ToListAsync(cancellationToken);

            // Under the direct method an invoice has no separate tax.
            var direct = PolicyRules.ValueOn(policies, PolicyKind.VatMethod, voucher.PostingDate) == nameof(VatMethod.DirectOnRevenue);
            if (!direct && !await db.Vouchers.AnyAsync(v => v.Id == voucher.Id && v.VatLines.Any(), cancellationToken))
            {
                warnings.Add(new VoucherIssue("invoice.no_vat_lines", VoucherTexts.NoVatLinesWarning));
            }

            // A dataset without warehouses, or one that counts stock periodically, never books cost per sale.
            var periodic = PolicyRules.ValueOn(policies, PolicyKind.InventorySystem, voucher.PostingDate) == nameof(InventorySystem.Periodic);
            if (voucher.Type == VoucherType.SalesInvoice && voucher.TradeKind != TradeKind.Services && !periodic
                && voucher.Lines.Any(l => l.Kind == VoucherLineKind.Main && l.WarehouseId is null)
                && await db.CatalogItems.AnyAsync(c => c.CatalogType == "warehouses" && c.IsActive, cancellationToken))
            {
                warnings.Add(new VoucherIssue("invoice.no_cost", VoucherTexts.NoCostWarning));
            }
        }

        if (voucher.Type == VoucherType.PurchaseAdjustment)
        {
            var stocked = await db.VoucherLines.AsNoTracking()
                .Where(l => l.VoucherId == voucher.ParentVoucherId && l.Kind == VoucherLineKind.Main && l.WarehouseId != null)
                .Select(l => l.DebitAccountId)
                .ToListAsync(cancellationToken);
            if (voucher.Lines.Any(l => l.Kind == VoucherLineKind.Main && l.WarehouseId is null && stocked.Contains(l.CreditAccountId)))
            {
                warnings.Add(voucher.AdjustmentKind switch
                {
                    AdjustmentKind.Return => new VoucherIssue("stock.return_outside", VoucherTexts.ReturnOutsideStockWarning),
                    AdjustmentKind.Correction => new VoucherIssue("stock.correction_outside", VoucherTexts.CorrectionOutsideStockWarning),
                    _ => new VoucherIssue("stock.allowance_outside", VoucherTexts.AllowanceOutsideStockWarning),
                });
            }
        }

        if (voucher.Type == VoucherType.SalesAdjustment && voucher.AdjustmentKind == AdjustmentKind.Return
            && voucher.Lines.Any(l => l.Kind == VoucherLineKind.Main && l.WarehouseId is null && l.SourceLineId is null)
            && await db.VoucherLines.AnyAsync(
                l => l.VoucherId == voucher.ParentVoucherId && l.Kind == VoucherLineKind.Main && l.WarehouseId != null, cancellationToken))
        {
            warnings.Add(new VoucherIssue("stock.return_outside", VoucherTexts.SalesReturnOutsideStockWarning));
        }

        await CheckCashAsync(db, [voucher, .. payments], warnings, cancellationToken);
        return warnings;
    }

    /// <summary>Compares balances at the end of each day, from the posting date on, so a back-dated payment is caught too.</summary>
    private static async Task CheckCashAsync(
        IDatasetDbContext db, IReadOnlyList<Voucher> vouchers, List<VoucherIssue> warnings, CancellationToken cancellationToken)
    {
        var lines = vouchers.SelectMany(v => v.Lines).ToList();
        var ids = lines.SelectMany(l => new[] { l.DebitAccountId, l.CreditAccountId }).Distinct().ToList();
        var cash = await db.Accounts.AsNoTracking()
            .Where(a => ids.Contains(a.Id) && a.Number.StartsWith("111"))
            .Select(a => new { a.Id, a.Number })
            .ToListAsync(cancellationToken);
        var date = vouchers[0].PostingDate;
        foreach (var account in cash.OrderBy(a => a.Number, StringComparer.Ordinal))
        {
            var change = lines.Where(l => l.DebitAccountId == account.Id).Sum(l => l.Amount)
                - lines.Where(l => l.CreditAccountId == account.Id).Sum(l => l.Amount);
            if (change >= 0m)
            {
                continue;
            }

            var days = await db.LedgerEntries.AsNoTracking()
                .Where(e => e.AccountId == account.Id)
                .GroupBy(e => e.PostingDate)
                .Select(g => new { Date = g.Key, Amount = g.Sum(e => e.Side == LedgerSide.Debit ? e.Amount : -e.Amount) })
                .ToListAsync(cancellationToken);
            var balance = days.Where(d => d.Date <= date).Sum(d => d.Amount) + change;
            var (lowest, lowestOn) = (balance, date);
            foreach (var day in days.Where(d => d.Date > date).OrderBy(d => d.Date))
            {
                balance += day.Amount;
                if (balance < lowest)
                {
                    (lowest, lowestOn) = (balance, day.Date);
                }
            }

            if (lowest < 0m)
            {
                warnings.Add(new VoucherIssue("cash.negative", string.Format(Vietnamese, VoucherTexts.CashNegativeWarning, account.Number, -lowest, lowestOn)));
            }
        }
    }
}

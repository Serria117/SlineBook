using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Persistence;
using SlineBook.Application.Reports;
using SlineBook.Domain.Partners;
using SlineBook.Domain.Policies;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Application.Vouchers;

/// <summary>
/// Things that are allowed but often a mistake, shown before posting for the user to confirm (ADR-069): an invoice
/// without VAT lines, goods sold or returned without going through a warehouse, and cash going below zero. Also a sale
/// that takes a customer over the credit limit or adds to overdue debt (ADR-040), and tax split off in a dataset that
/// declares VAT by the direct method (ADR-073).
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
        var isInvoice = voucher.Type is VoucherType.PurchaseInvoice or VoucherType.SalesInvoice;
        if (isInvoice || voucher.Type is VoucherType.PurchaseAdjustment or VoucherType.SalesAdjustment)
        {
            var policies = await db.AccountingPolicies.AsNoTracking()
                .Where(p => p.Kind == PolicyKind.VatMethod || p.Kind == PolicyKind.InventorySystem)
                .ToListAsync(cancellationToken);

            // Under the direct method an invoice has no separate tax.
            var direct = PolicyRules.ValueOn(policies, PolicyKind.VatMethod, voucher.PostingDate) == nameof(VatMethod.DirectOnRevenue);
            if (direct && await db.Vouchers.AnyAsync(v => v.Id == voucher.Id && v.VatLines.Any(l => l.VatAmount > 0m), cancellationToken))
            {
                warnings.Add(new VoucherIssue("invoice.direct_vat", VoucherTexts.DirectVatWarning));
            }

            if (isInvoice && !direct && !await db.Vouchers.AnyAsync(v => v.Id == voucher.Id && v.VatLines.Any(), cancellationToken))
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

        if (voucher.Type == VoucherType.SalesInvoice && voucher.PartnerId is { } customer)
        {
            await CheckDebtAsync(db, voucher, payments, customer, warnings, cancellationToken);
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

    /// <summary>Only an invoice that adds debt is checked: what is paid on entry does not count.</summary>
    private static async Task CheckDebtAsync(
        IDatasetDbContext db, Voucher voucher, IReadOnlyList<Voucher> payments, Guid customer, List<VoucherIssue> warnings, CancellationToken cancellationToken)
    {
        var lines = voucher.Lines.Concat(payments.SelectMany(p => p.Lines)).Where(l => l.PartnerId == customer).ToList();
        var ids = lines.SelectMany(l => new[] { l.DebitAccountId, l.CreditAccountId }).Distinct().ToList();
        var receivable = (await db.Accounts.AsNoTracking()
                .Where(a => ids.Contains(a.Id) && a.Number.StartsWith("131"))
                .Select(a => a.Id)
                .ToListAsync(cancellationToken))
            .ToHashSet();
        var added = voucher.Lines.Where(l => l.PartnerId == customer && receivable.Contains(l.DebitAccountId)).Sum(l => l.Amount)
            - payments.SelectMany(p => p.Lines).Where(l => l.PartnerId == customer && receivable.Contains(l.CreditAccountId)).Sum(l => l.Amount);
        if (added <= 0m)
        {
            return;
        }

        var limit = await (
            from r in db.PartnerRoles.AsNoTracking()
            join g in db.PartnerGroups.AsNoTracking() on r.GroupId equals g.Id into groups
            from g in groups.DefaultIfEmpty()
            where r.PartnerId == customer && r.Role == PartnerRoleType.Customer
            select r.CreditLimit ?? (g == null ? null : g.DefaultCreditLimit))
            .SingleOrDefaultAsync(cancellationToken);
        if (limit is { } most)
        {
            // All posted entries, whatever their date.
            var balance = await (
                from e in db.LedgerEntries.AsNoTracking()
                join a in db.Accounts.AsNoTracking() on e.AccountId equals a.Id
                where e.PartnerId == customer && a.Number.StartsWith("131")
                select e.Side == LedgerSide.Debit ? e.Amount : -e.Amount)
                .SumAsync(cancellationToken);
            var exposure = balance + added;
            if (exposure > most)
            {
                warnings.Add(new VoucherIssue("debt.over_limit", string.Format(Vietnamese, VoucherTexts.OverCreditLimitWarning, exposure, most, exposure - most)));
            }
        }

        var overdue = (await DebtData.OpenItemsAsync(db, DebtSide.Receivable, voucher.PostingDate, customer, cancellationToken))
            .Where(i => i.IsOverdue)
            .Sum(i => i.Open);
        if (overdue > 0m)
        {
            warnings.Add(new VoucherIssue("debt.overdue", string.Format(Vietnamese, VoucherTexts.OverdueDebtWarning, overdue, voucher.PostingDate)));
        }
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

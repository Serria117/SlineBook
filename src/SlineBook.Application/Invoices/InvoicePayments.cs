using SlineBook.Domain.Common;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Application.Invoices;

/// <summary>Links an invoice to the receipt/payment generated for it (D1, ADR-033).</summary>
internal static class InvoicePayments
{
    public static bool IsInvoice(Voucher voucher) => voucher.Type is VoucherType.PurchaseInvoice or VoucherType.SalesInvoice;

    public static bool IsAdjustment(Voucher voucher) => voucher.Type is VoucherType.PurchaseAdjustment or VoucherType.SalesAdjustment;

    /// <summary>
    /// Settles a posted adjustment against what is still open on its original invoice, oldest line first. What the
    /// invoice no longer owes (already paid) stays unsettled, as a balance the partner owes back.
    /// </summary>
    public static IReadOnlyList<Settlement> SettleAdjustment(
        Voucher adjustment,
        IReadOnlyList<LedgerEntry> adjustmentEntries,
        IReadOnlyList<LedgerEntry> originalEntries,
        IReadOnlyDictionary<Guid, decimal> alreadySettled)
    {
        var isPurchase = adjustment.Type == VoucherType.PurchaseAdjustment;
        var increaseSide = isPurchase ? LedgerSide.Credit : LedgerSide.Debit;
        var decreaseSide = isPurchase ? LedgerSide.Debit : LedgerSide.Credit;
        var increases = originalEntries
            .Where(e => e.Side == increaseSide && e.PartnerId is not null)
            .OrderBy(e => e.Seq)
            .Select(e => (Entry: e, Open: e.Amount - alreadySettled.GetValueOrDefault(e.Id)))
            .ToList();

        var settlements = new List<Settlement>();
        foreach (var decrease in adjustmentEntries.Where(e => e.Side == decreaseSide && e.PartnerId is not null).OrderBy(e => e.Seq))
        {
            var remaining = decrease.Amount - alreadySettled.GetValueOrDefault(decrease.Id);
            for (var i = 0; i < increases.Count && remaining > 0m; i++)
            {
                var (increase, open) = increases[i];
                if (open <= 0m || increase.AccountId != decrease.AccountId || increase.PartnerId != decrease.PartnerId)
                {
                    continue;
                }

                var amount = Math.Min(remaining, open);
                settlements.Add(Settlement.Create(
                    decrease.PartnerId!.Value, decrease.AccountId, increase.Id, decrease.Id, amount, adjustment.PostingDate, SettlementKind.Adjustment));
                increases[i] = (increase, open - amount);
                remaining -= amount;
            }
        }

        return settlements;
    }

    /// <summary>
    /// Settlements (kind AutoImmediate) that pay the invoice's debt entries with the payment's entry, oldest line first,
    /// for the payment amount. Purchase: credits on 331 against the debit on 331; sale: debits on 131 against the credit on 131.
    /// </summary>
    public static IReadOnlyList<Settlement> Settle(
        Voucher invoice,
        IReadOnlyList<LedgerEntry> invoiceEntries,
        Voucher payment,
        IReadOnlyList<LedgerEntry> paymentEntries)
    {
        var isPurchase = invoice.Type == VoucherType.PurchaseInvoice;
        var increaseSide = isPurchase ? LedgerSide.Credit : LedgerSide.Debit;
        var decreaseSide = isPurchase ? LedgerSide.Debit : LedgerSide.Credit;

        // The debt account is the one of the payment line that is not the cash or bank side.
        var decrease = paymentEntries.Single(e => e.Side == decreaseSide && e.PartnerId is not null);
        var increases = invoiceEntries
            .Where(e => e.Side == increaseSide && e.AccountId == decrease.AccountId && e.PartnerId == decrease.PartnerId)
            .OrderBy(e => e.Seq)
            .ToList();

        var settlements = new List<Settlement>();
        var remaining = decrease.Amount;
        foreach (var increase in increases)
        {
            if (remaining <= 0m)
            {
                break;
            }

            var amount = Math.Min(remaining, increase.Amount);
            settlements.Add(Settlement.Create(
                decrease.PartnerId!.Value,
                decrease.AccountId,
                increase.Id,
                decrease.Id,
                amount,
                payment.PostingDate,
                SettlementKind.AutoImmediate));
            remaining -= amount;
        }

        if (remaining > 0m)
        {
            throw new DomainException("invoice.payment_exceeds_debt", "Số tiền thanh toán ngay lớn hơn công nợ của hóa đơn.");
        }

        return settlements;
    }
}

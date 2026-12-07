using SlineBook.Domain.Common;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Application.Invoices;

/// <summary>Links an invoice to the receipt/payment generated for it (D1, ADR-033).</summary>
internal static class InvoicePayments
{
    public static bool IsInvoice(Voucher voucher) => voucher.Type is VoucherType.PurchaseInvoice or VoucherType.SalesInvoice;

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

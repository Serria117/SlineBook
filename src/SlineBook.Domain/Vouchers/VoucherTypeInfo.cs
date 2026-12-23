namespace SlineBook.Domain.Vouchers;

/// <summary>Static facts about voucher types.</summary>
public static class VoucherTypeInfo
{
    /// <summary>
    /// Default number prefix (mockup: <c>PC00125</c> = prefix + 5 digits, not reset by year, approved 2026-12-06).
    /// The prefixes other than PC and PT are working defaults; the owner may change them.
    /// </summary>
    public static string DefaultPrefix(VoucherType type) => type switch
    {
        VoucherType.PurchaseInvoice => "MH",
        VoucherType.SalesInvoice => "BH",
        VoucherType.CashReceipt => "PT",
        VoucherType.CashPayment => "PC",
        VoucherType.BankCredit => "BC",
        VoucherType.BankDebit => "BN",
        VoucherType.General => "NK",
        VoucherType.Offset => "BT",
        VoucherType.Opening => "DK",
        VoucherType.VatDirectClosing => "TD",
        VoucherType.VatClosing => "KC",
        VoucherType.PurchaseAdjustment => "GM",
        VoucherType.SalesAdjustment => "GB",
        VoucherType.ProfitClosing => "KQ",
        VoucherType.ProfitCarryForward => "CL",
        VoucherType.StockReceipt => "PNK",
        VoucherType.StockIssue => "PXK",
        VoucherType.StockTransfer => "PCK",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    /// <summary>The stock vouchers without an invoice (ADR-074, ADR-075); only their own forms may write them.</summary>
    public static bool IsStockVoucher(VoucherType type) =>
        type is VoucherType.StockReceipt or VoucherType.StockIssue or VoucherType.StockTransfer;

    /// <summary>Invoices can be paid on entry (D1), which creates a linked receipt/payment.</summary>
    public static bool SupportsImmediatePayment(VoucherType type) =>
        type is VoucherType.PurchaseInvoice or VoucherType.SalesInvoice;

    /// <summary>The cash/bank voucher generated for an invoice paid on entry.</summary>
    public static VoucherType PaymentVoucherType(VoucherType invoice, PaymentMethod method) => (invoice, method) switch
    {
        (VoucherType.PurchaseInvoice, PaymentMethod.Cash) => VoucherType.CashPayment,
        (VoucherType.PurchaseInvoice, PaymentMethod.Bank) => VoucherType.BankDebit,
        (VoucherType.SalesInvoice, PaymentMethod.Cash) => VoucherType.CashReceipt,
        (VoucherType.SalesInvoice, PaymentMethod.Bank) => VoucherType.BankCredit,
        _ => throw new ArgumentException("Loại chứng từ hoặc phương thức thanh toán không có phiếu thanh toán tương ứng."),
    };
}

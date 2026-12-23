using SlineBook.Domain.Vouchers;

namespace SlineBook.UI.Shell;

/// <summary>One entry of the "Lập chứng từ nhanh" menu: opens an empty voucher form.</summary>
/// <param name="ModuleId">Module whose permission and visibility gate the entry.</param>
/// <param name="Type">Voucher type to create.</param>
/// <param name="Code">Short voucher code shown next to the title.</param>
public sealed record QuickCreateEntry(string ModuleId, VoucherType Type, string Code)
{
    public string Title => VoucherPageTexts.TypeName(Type);
}

public static class QuickCreate
{
    public static IReadOnlyList<QuickCreateEntry> Entries { get; } =
    [
        new("cash-receipts", VoucherType.CashReceipt, "PT"),
        new("cash-payments", VoucherType.CashPayment, "PC"),
        new("bank-credits", VoucherType.BankCredit, "BC"),
        new("bank-debits", VoucherType.BankDebit, "BN"),
        new("general-vouchers", VoucherType.General, "NK"),
        new("offset-vouchers", VoucherType.Offset, "BT"),
        new("stock-receipts", VoucherType.StockReceipt, "PNK"),
        new("stock-issues", VoucherType.StockIssue, "PXK"),
        new("stock-transfers", VoucherType.StockTransfer, "PCK"),
    ];

    /// <summary>
    /// Opens the voucher list of <paramref name="entry"/> and asks it to show the new-voucher dialog (new records are
    /// always entered in a modal dialog, never in a new tab).
    /// </summary>
    public static void OpenNew(IShellService shell, NewRecordBroker broker, QuickCreateEntry entry)
    {
        broker.Request(entry.Type);
        shell.OpenModule(entry.ModuleId);
    }
}

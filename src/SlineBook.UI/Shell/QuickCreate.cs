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
    ];

    /// <summary>Opens a new empty voucher of <paramref name="type"/> in its own tab.</summary>
    public static void OpenNew(IShellService shell, VoucherType type) =>
        shell.OpenTab(new TabRequest(
            $"voucher:new:{type}:{Guid.NewGuid():N}",
            VoucherPageTexts.NewTitle,
            type is VoucherType.General or VoucherType.Offset ? typeof(Pages.VoucherForm) : typeof(Pages.CashBankVoucherForm),
            new Dictionary<string, object?> { [nameof(Pages.VoucherForm.VoucherId)] = null, [nameof(Pages.VoucherForm.Type)] = type }));
}

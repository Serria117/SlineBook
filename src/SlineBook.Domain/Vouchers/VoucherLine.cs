using SlineBook.Domain.Common;

namespace SlineBook.Domain.Vouchers;

/// <summary>Values of one posting line, as entered or produced by the posting engine.</summary>
public sealed record VoucherLineInput(
    Guid DebitAccountId,
    Guid CreditAccountId,
    decimal Amount,
    Guid? PartnerId = null,
    Guid? ItemId = null,
    Guid? CostItemId = null,
    Guid? DepartmentId = null,
    string? Description = null,
    VoucherLineKind Kind = VoucherLineKind.Main,
    Guid? DebitBankAccountId = null,
    Guid? CreditBankAccountId = null,
    int? VatLineNo = null,
    string? ItemName = null,
    decimal? Quantity = null,
    decimal? UnitPrice = null,
    string? UnitName = null,
    Guid? WarehouseId = null,
    decimal? DiscountRate = null,
    decimal DiscountAmount = 0m,
    string? VatKey = null,
    Guid? SourceLineId = null,
    Guid? ToWarehouseId = null);

/// <summary>
/// One posting line of a voucher: exactly one debit account and one credit account (ADR-032). Posting a voucher
/// writes two ledger rows per line, each carrying the other account as its counter account.
/// </summary>
public sealed class VoucherLine : Entity
{
    public const int DescriptionMaxLength = 500;
    public const int ItemNameMaxLength = 255;
    public const int UnitNameMaxLength = 50;

    private VoucherLine()
    {
    }

    public Guid VoucherId { get; private set; }

    public int LineNo { get; private set; }

    public VoucherLineKind Kind { get; private set; }

    public Guid DebitAccountId { get; private set; }

    public Guid CreditAccountId { get; private set; }

    public decimal Amount { get; private set; }

    /// <summary>Required (by the Application layer) when either account is a debt account such as 131 or 331.</summary>
    public Guid? PartnerId { get; private set; }

    public Guid? ItemId { get; private set; }

    /// <summary>Warehouse the goods of this line go into or out of; null when the line does not go through stock.</summary>
    public Guid? WarehouseId { get; private set; }

    /// <summary>On a transfer line, the warehouse the goods go to (<see cref="WarehouseId"/> is the one they leave); null otherwise.</summary>
    public Guid? ToWarehouseId { get; private set; }

    /// <summary>Name of the goods on this line: filled from the catalog item when picked, then free to edit; never written back to the catalog.</summary>
    public string? ItemName { get; private set; }

    public decimal? Quantity { get; private set; }

    /// <summary>Price per unit as entered on this line; not written back to the item.</summary>
    public decimal? UnitPrice { get; private set; }

    public string? UnitName { get; private set; }

    /// <summary>Discount percent as entered; null when the discount was typed as an amount or there is none.</summary>
    public decimal? DiscountRate { get; private set; }

    /// <summary>Discount shown on the invoice line. <see cref="Amount"/> is already net of it, so postings, VAT and stock use the net.</summary>
    public decimal DiscountAmount { get; private set; }

    public Guid? CostItemId { get; private set; }

    public Guid? DepartmentId { get; private set; }

    /// <summary>Own bank account of the debit side when that account is a bank (112x) account (ADR-041).</summary>
    public Guid? DebitBankAccountId { get; private set; }

    /// <summary>Own bank account of the credit side when that account is a bank (112x) account.</summary>
    public Guid? CreditBankAccountId { get; private set; }

    public string? Description { get; private set; }

    /// <summary>The VAT line a Tax line belongs to (null on other lines).</summary>
    public Guid? VatLineId { get; private set; }

    /// <summary>
    /// On a line of a purchase return or of a sales return, the line of the original invoice whose goods go back; on a Cost
    /// line of a stock issue or transfer voucher, the line it prices; null on every other line.
    /// </summary>
    public Guid? SourceLineId { get; private set; }

    /// <summary>VAT rate of the line, or of the tax it posts (<see cref="VatCost.KeyOf"/>); null when nobody said.</summary>
    public string? VatKey { get; private set; }

    /// <summary>
    /// Cost-of-goods line (632 against the inventory account) added to a posted sales voucher by the stock costing;
    /// removed when the voucher is unposted. It does not count in the voucher total.
    /// </summary>
    public static VoucherLine CreateCost(Guid voucherId, int lineNo, VoucherLineInput input) =>
        Create(voucherId, lineNo, input with { Kind = VoucherLineKind.Cost });

    internal static VoucherLine Create(Guid voucherId, int lineNo, VoucherLineInput input, Guid? vatLineId = null)
    {
        if (input.DebitAccountId == Guid.Empty || input.CreditAccountId == Guid.Empty)
        {
            throw new DomainException("voucher.line_account_required", $"Dòng {lineNo}: chưa chọn TK Nợ hoặc TK Có.");
        }

        // A transfer between warehouses that keep the goods on the same account has that account on both sides.
        var isTransfer = input.Kind == VoucherLineKind.StockTransfer;
        if (input.DebitAccountId == input.CreditAccountId && !isTransfer)
        {
            throw new DomainException("voucher.line_same_account", $"Dòng {lineNo}: TK Nợ và TK Có không được trùng nhau.");
        }

        if (input.Kind is VoucherLineKind.StockIssue or VoucherLineKind.StockTransfer)
        {
            if (input.Amount != 0m)
            {
                throw new DomainException("voucher.line_amount_invalid", $"Dòng {lineNo}: giá trị xuất kho do hệ thống tính, không nhập số tiền.");
            }
        }
        else if (input.Amount <= 0m)
        {
            throw new DomainException("voucher.line_amount_invalid", $"Dòng {lineNo}: số tiền phải lớn hơn 0.");
        }

        if (isTransfer
                ? input.WarehouseId is null || input.ToWarehouseId is null || input.ToWarehouseId == input.WarehouseId
                : input.ToWarehouseId is not null)
        {
            throw new DomainException("voucher.line_warehouse_invalid", $"Dòng {lineNo}: kho chuyển đến không hợp lệ.");
        }

        if (!Enum.IsDefined(input.Kind))
        {
            throw new DomainException("voucher.line_kind_invalid", $"Dòng {lineNo}: loại dòng không hợp lệ.");
        }

        var itemName = input.ItemName?.Trim();
        if (itemName is { Length: > ItemNameMaxLength })
        {
            throw new DomainException("voucher.line_item_name_too_long", $"Dòng {lineNo}: tên hàng tối đa {ItemNameMaxLength} ký tự.");
        }

        if (input.Quantity is < 0m || input.UnitPrice is < 0m)
        {
            throw new DomainException("voucher.line_quantity_invalid", $"Dòng {lineNo}: số lượng và đơn giá không được âm.");
        }

        if (input.DiscountAmount < 0m || input.DiscountRate is < 0m or > 100m)
        {
            throw new DomainException("voucher.line_discount_invalid", $"Dòng {lineNo}: chiết khấu không hợp lệ.");
        }

        var unitName = input.UnitName?.Trim();
        if (unitName is { Length: > UnitNameMaxLength })
        {
            throw new DomainException("voucher.line_unit_too_long", $"Dòng {lineNo}: đơn vị tính tối đa {UnitNameMaxLength} ký tự.");
        }

        var description = input.Description?.Trim();
        if (description is { Length: > DescriptionMaxLength })
        {
            throw new DomainException("voucher.line_description_too_long", $"Dòng {lineNo}: diễn giải tối đa {DescriptionMaxLength} ký tự.");
        }

        return new VoucherLine
        {
            VoucherId = voucherId,
            LineNo = lineNo,
            Kind = input.Kind,
            DebitAccountId = input.DebitAccountId,
            CreditAccountId = input.CreditAccountId,
            Amount = input.Amount,
            PartnerId = input.PartnerId,
            ItemId = input.ItemId,
            WarehouseId = input.WarehouseId,
            ToWarehouseId = input.ToWarehouseId,
            ItemName = string.IsNullOrEmpty(itemName) ? null : itemName,
            Quantity = input.Quantity,
            UnitPrice = input.UnitPrice,
            UnitName = string.IsNullOrEmpty(unitName) ? null : unitName,
            DiscountRate = input.DiscountRate,
            DiscountAmount = input.DiscountAmount,
            CostItemId = input.CostItemId,
            DepartmentId = input.DepartmentId,
            DebitBankAccountId = input.DebitBankAccountId,
            CreditBankAccountId = input.CreditBankAccountId,
            VatLineId = vatLineId,
            SourceLineId = input.SourceLineId,
            VatKey = string.IsNullOrWhiteSpace(input.VatKey) ? null : input.VatKey,
            Description = string.IsNullOrEmpty(description) ? null : description,
        };
    }
}

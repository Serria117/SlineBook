using SlineBook.Domain.Common;

namespace SlineBook.Domain.EInvoices;

public enum ItemMatchKey
{
    /// <summary>The seller's item code.</summary>
    Code = 1,

    /// <summary>The normalized item name.</summary>
    Name = 2,
}

/// <summary>
/// What the user chose for a line of this partner's invoices, so the next invoice is matched by itself (ADR-057).
/// No <see cref="ItemId"/> means the line goes straight to the account.
/// </summary>
public sealed class ItemMapping : Entity
{
    public const int KeyMaxLength = 400;
    public const int UnitKeyMaxLength = 50;
    public const int ItemNameMaxLength = 1000;

    private ItemMapping()
    {
    }

    public ItemMapping(Guid partnerId, EInvoiceDirection direction, ItemMatchKey keyKind, string key, string unitKey)
    {
        PartnerId = partnerId;
        Direction = direction;
        KeyKind = keyKind;
        Key = key;
        UnitKey = unitKey;
    }

    public Guid PartnerId { get; private set; }

    public EInvoiceDirection Direction { get; private set; }

    public ItemMatchKey KeyKind { get; private set; }

    public string Key { get; private set; } = string.Empty;

    public string UnitKey { get; private set; } = string.Empty;

    public Guid? ItemId { get; private set; }

    public Guid AccountId { get; private set; }

    /// <summary>Units of the item in one unit of the invoice (a box of 24 bottles = 24).</summary>
    public decimal UnitFactor { get; private set; } = 1m;

    public string LastItemName { get; private set; } = string.Empty;

    public DateTimeOffset LastUsedAt { get; private set; }

    public void Remember(Guid? itemId, Guid accountId, decimal unitFactor, string itemName, DateTimeOffset at)
    {
        ItemId = itemId;
        AccountId = accountId;
        UnitFactor = unitFactor;
        LastItemName = EInvoice.Cut(itemName, ItemNameMaxLength) ?? string.Empty;
        LastUsedAt = at;
    }

    /// <summary>The key of an item code or name; empty when there is nothing to match on.</summary>
    public static string KeyOf(string? value)
    {
        var key = SearchText.Normalize(value ?? string.Empty);
        return key.Length <= KeyMaxLength ? key : key[..KeyMaxLength];
    }

    /// <summary>
    /// The name without what changes from one period to the next: every word holding a digit and the words that
    /// announce a period. Empty when too little is left to recognise anything by (ADR-060).
    /// </summary>
    public static string LooseKeyOf(string? name)
    {
        var words = new string(KeyOf(name).Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => !w.Any(char.IsDigit) && w is not ("thang" or "quy" or "nam" or "ngay" or "ky" or "dot"))
            .ToList();
        return words.Count < 2 ? string.Empty : string.Join(' ', words);
    }

    public static string UnitKeyOf(string? unit)
    {
        var key = SearchText.Normalize(unit ?? string.Empty);
        return key.Length <= UnitKeyMaxLength ? key : key[..UnitKeyMaxLength];
    }
}

/// <summary>What was chosen last time for one partner: used when a line has no mapping of its own.</summary>
public sealed class PartnerImportDefault : Entity
{
    private PartnerImportDefault()
    {
    }

    public PartnerImportDefault(Guid partnerId, EInvoiceDirection direction)
    {
        PartnerId = partnerId;
        Direction = direction;
    }

    public Guid PartnerId { get; private set; }

    public EInvoiceDirection Direction { get; private set; }

    /// <summary>Marks the partner that takes the sales to buyers without a tax code (D6).</summary>
    public const string RetailTaxCode = "*";

    /// <summary>
    /// Tax code seen on the invoices (seller of a purchase, buyer of a sale), so the partner is found even when the
    /// catalog says otherwise; <see cref="RetailTaxCode"/> for the retail partner.
    /// </summary>
    public string SellerTaxCode { get; private set; } = string.Empty;

    public Guid? AccountId { get; private set; }

    public Guid? WarehouseId { get; private set; }

    /// <summary>Record the whole invoice as one line (D13).</summary>
    public bool Collapse { get; private set; }

    /// <summary>On sales, lines without an item go to a services voucher when the account serves both kinds.</summary>
    public bool UnassignedIsService { get; private set; }

    public void Remember(string sellerTaxCode, Guid? accountId, Guid? warehouseId, bool collapse, bool unassignedIsService)
    {
        SellerTaxCode = sellerTaxCode;
        AccountId = accountId;
        WarehouseId = warehouseId;
        Collapse = collapse;
        UnassignedIsService = unassignedIsService;
    }

    public void StopBeingRetail() => SellerTaxCode = string.Empty;
}

public enum EInvoiceLinkKind
{
    /// <summary>The voucher was made from the invoice.</summary>
    Generated = 1,

    /// <summary>The voucher had been entered by hand and was tied to the invoice afterwards.</summary>
    Linked = 2,
}

/// <summary>Ties an inbox invoice to a voucher; deleting the voucher drops the tie.</summary>
public sealed class EInvoiceVoucher : Entity
{
    private EInvoiceVoucher()
    {
    }

    public EInvoiceVoucher(Guid invoiceId, Guid voucherId, EInvoiceLinkKind kind)
    {
        EInvoiceId = invoiceId;
        VoucherId = voucherId;
        Kind = kind;
    }

    public Guid EInvoiceId { get; private set; }

    public Guid VoucherId { get; private set; }

    public EInvoiceLinkKind Kind { get; private set; }
}

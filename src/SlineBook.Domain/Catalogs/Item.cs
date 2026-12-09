using SlineBook.Domain.Common;

namespace SlineBook.Domain.Catalogs;

/// <summary>Kind of a goods/service item (owner decisions 2026-12-09). Decides on which voucher kind it is offered.</summary>
public enum ItemKind
{
    /// <summary>Hàng hóa.</summary>
    Goods = 1,

    /// <summary>Nguyên vật liệu.</summary>
    Material = 2,

    /// <summary>Công cụ, dụng cụ.</summary>
    Tool = 3,

    /// <summary>Thành phẩm.</summary>
    FinishedProduct = 4,

    /// <summary>Dịch vụ.</summary>
    Service = 5,
}

/// <summary>
/// An item of the goods and materials catalog ("Vật tư, hàng hóa"): code, name, kind, unit, default purchase and sales
/// account and default VAT rate. Replaces the generic catalog record of the same name; the ids were carried over so
/// voucher lines that already point at an item stay valid.
/// </summary>
public sealed class Item : AuditableEntity
{
    public const int CodeMaxLength = 50;
    public const int NameMaxLength = 255;
    public const int NoteMaxLength = 1000;
    public const int SearchTextMaxLength = 1000;

    private Item()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string CodeNormalized { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public ItemKind Kind { get; private set; } = ItemKind.Goods;

    /// <summary>Unit of measure: a record of the generic catalog "units".</summary>
    public Guid? UnitId { get; private set; }

    /// <summary>Account a purchase line of this item goes to (stock, expense), filled in on the line when it is empty.</summary>
    public Guid? PurchaseAccountId { get; private set; }

    /// <summary>Revenue account of a sales line of this item.</summary>
    public Guid? SalesAccountId { get; private set; }

    /// <summary>Default VAT rate in percent; used only when the user asks for tax lines to be built from the goods lines.</summary>
    public decimal? DefaultVatRate { get; private set; }

    public string? Note { get; private set; }

    public bool IsActive { get; private set; } = true;

    public string SearchText { get; private set; } = string.Empty;

    public static string NormalizeCode(string code) => (code ?? string.Empty).Trim().ToUpperInvariant();

    public static Item Create(
        string code, string name, ItemKind kind, Guid? unitId, Guid? purchaseAccountId, Guid? salesAccountId,
        decimal? defaultVatRate, string? note)
    {
        var item = new Item();
        item.Apply(code, name, kind, unitId, purchaseAccountId, salesAccountId, defaultVatRate, note, true);
        return item;
    }

    public void Update(
        string code, string name, ItemKind kind, Guid? unitId, Guid? purchaseAccountId, Guid? salesAccountId,
        decimal? defaultVatRate, string? note, bool isActive) =>
        Apply(code, name, kind, unitId, purchaseAccountId, salesAccountId, defaultVatRate, note, isActive);

    private void Apply(
        string code, string name, ItemKind kind, Guid? unitId, Guid? purchaseAccountId, Guid? salesAccountId,
        decimal? defaultVatRate, string? note, bool isActive)
    {
        var cleanCode = (code ?? string.Empty).Trim();
        if (cleanCode.Length == 0)
        {
            throw new DomainException("item.code_required", "Nhập mã hàng.");
        }

        if (cleanCode.Length > CodeMaxLength)
        {
            throw new DomainException("item.code_too_long", $"Mã hàng tối đa {CodeMaxLength} ký tự.");
        }

        var cleanName = (name ?? string.Empty).Trim();
        if (cleanName.Length == 0)
        {
            throw new DomainException("item.name_required", "Nhập tên hàng.");
        }

        if (cleanName.Length > NameMaxLength)
        {
            throw new DomainException("item.name_too_long", $"Tên hàng tối đa {NameMaxLength} ký tự.");
        }

        if (!Enum.IsDefined(kind))
        {
            throw new DomainException("item.kind_invalid", "Loại hàng không hợp lệ.");
        }

        if (defaultVatRate is < 0m or > 100m)
        {
            throw new DomainException("item.vat_rate_invalid", "Thuế suất phải từ 0 đến 100%.");
        }

        var cleanNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (cleanNote is { Length: > NoteMaxLength })
        {
            throw new DomainException("item.note_too_long", $"Ghi chú tối đa {NoteMaxLength} ký tự.");
        }

        Code = cleanCode;
        CodeNormalized = NormalizeCode(cleanCode);
        Name = cleanName;
        Kind = kind;
        UnitId = unitId;
        PurchaseAccountId = purchaseAccountId;
        SalesAccountId = salesAccountId;
        DefaultVatRate = defaultVatRate;
        Note = cleanNote;
        IsActive = isActive;
        var normalized = Common.SearchText.Normalize($"{Code} {Name} {Note}");
        SearchText = normalized.Length <= SearchTextMaxLength ? normalized : normalized[..SearchTextMaxLength];
    }

    /// <summary>Kinds offered on a voucher: purchase goods, purchase services, sales goods, sales services.</summary>
    public static IReadOnlyList<ItemKind> KindsFor(bool isPurchase, Vouchers.TradeKind tradeKind) => tradeKind == Vouchers.TradeKind.Services
        ? [ItemKind.Service]
        : isPurchase
            ? [ItemKind.Goods, ItemKind.Material, ItemKind.Tool]
            : [ItemKind.Goods, ItemKind.FinishedProduct];
}

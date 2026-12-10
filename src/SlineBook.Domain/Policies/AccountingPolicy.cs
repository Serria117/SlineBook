using SlineBook.Domain.Common;

namespace SlineBook.Domain.Policies;

/// <summary>
/// One accounting policy value effective from a date ("chính sách kế toán theo ngày hiệu lực").
/// The value is the enum member name of the policy's type (see <see cref="PolicyCatalog"/>).
/// </summary>
public sealed class AccountingPolicy : AuditableEntity
{
    public const int NoteMaxLength = 500;

    private AccountingPolicy()
    {
    }

    public AccountingPolicy(PolicyKind kind, string value, DateOnly effectiveFrom, string? note = null)
    {
        if (!PolicyCatalog.IsValidValue(kind, value))
        {
            throw new DomainException("policy.value_invalid", $"Giá trị '{value}' không hợp lệ cho {kind}.");
        }

        Kind = kind;
        Value = value;
        EffectiveFrom = effectiveFrom;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    public PolicyKind Kind { get; private set; }

    public string Value { get; private set; } = string.Empty;

    public DateOnly EffectiveFrom { get; private set; }

    public string? Note { get; private set; }
}

/// <summary>Single-row business profile of a dataset ("hồ sơ nghiệp vụ").</summary>
public sealed class BusinessProfile
{
    public const int SingletonId = 1;

    /// <summary>Decision Q3 (2026-12-05): delivery 1 books in VND only.</summary>
    public const string DefaultCurrency = "VND";

    public int Id { get; set; } = SingletonId;

    public BusinessSector Sectors { get; private set; } = BusinessSector.Trade;

    public string AccountingCurrency { get; private set; } = DefaultCurrency;

    public int QuantityDecimals { get; private set; } = 2;

    public int UnitPriceDecimals { get; private set; }

    public int ForeignAmountDecimals { get; private set; } = 2;

    /// <summary>When true, issuing more than is in stock only warns; by default posting is blocked.</summary>
    public bool AllowNegativeStock { get; private set; }

    public void SetAllowNegativeStock(bool allow) => AllowNegativeStock = allow;

    public DateTimeOffset? UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }

    public static BusinessProfile Create(BusinessSector sectors, int quantityDecimals = 2, int unitPriceDecimals = 0, int foreignAmountDecimals = 2)
    {
        var profile = new BusinessProfile();
        profile.SetSectors(sectors);
        profile.SetDecimals(quantityDecimals, unitPriceDecimals, foreignAmountDecimals);
        return profile;
    }

    public void SetSectors(BusinessSector sectors)
    {
        if (!PolicyRules.IsValidSectorSet(sectors))
        {
            throw new DomainException("profile.sector_required", "Chọn ít nhất một lĩnh vực hoạt động.");
        }

        Sectors = sectors;
    }

    public void SetDecimals(int quantity, int unitPrice, int foreignAmount)
    {
        if (quantity is < 0 or > 6 || unitPrice is < 0 or > 6 || foreignAmount is < 0 or > 6)
        {
            throw new DomainException("profile.decimals_invalid", "Số chữ số thập phân từ 0 đến 6.");
        }

        QuantityDecimals = quantity;
        UnitPriceDecimals = unitPrice;
        ForeignAmountDecimals = foreignAmount;
    }
}

/// <summary>
/// Tỷ lệ % tính thuế GTGT trực tiếp trên doanh thu. Decision Q5 (2026-12-05): rates depend on the industry group
/// and the specific transaction, so they are configured by the user; nothing is seeded.
/// </summary>
public sealed class VatDirectRate : AuditableEntity
{
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 255;

    private VatDirectRate()
    {
    }

    public VatDirectRate(string code, string name, decimal ratePercent, DateOnly effectiveFrom, DateOnly? effectiveTo = null, string? note = null)
    {
        Code = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (Code.Length is 0 or > CodeMaxLength)
        {
            throw new DomainException("vatrate.code_invalid", "Mã nhóm từ 1 đến 20 ký tự.");
        }

        Update(name, ratePercent, effectiveFrom, effectiveTo, note);
        IsActive = true;
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public decimal RatePercent { get; private set; }

    public DateOnly EffectiveFrom { get; private set; }

    public DateOnly? EffectiveTo { get; private set; }

    public bool IsActive { get; private set; }

    public string? Note { get; private set; }

    public void Update(string name, decimal ratePercent, DateOnly effectiveFrom, DateOnly? effectiveTo, string? note)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > NameMaxLength)
        {
            throw new DomainException("vatrate.name_invalid", "Tên nhóm ngành nghề bắt buộc, tối đa 255 ký tự.");
        }

        if (ratePercent is < 0 or > 100 || decimal.Round(ratePercent, 2) != ratePercent)
        {
            throw new DomainException("vatrate.rate_invalid", "Tỷ lệ % từ 0 đến 100, tối đa 2 chữ số thập phân.");
        }

        if (effectiveTo is { } to && to < effectiveFrom)
        {
            throw new DomainException("vatrate.dates_invalid", "Ngày hết hiệu lực phải sau ngày hiệu lực.");
        }

        Name = name.Trim();
        RatePercent = ratePercent;
        EffectiveFrom = effectiveFrom;
        EffectiveTo = effectiveTo;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    public void SetActive(bool active) => IsActive = active;

    public bool AppliesOn(DateOnly date) => IsActive && date >= EffectiveFrom && (EffectiveTo is null || date <= EffectiveTo);
}

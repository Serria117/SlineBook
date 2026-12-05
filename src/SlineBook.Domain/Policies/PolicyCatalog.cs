using SlineBook.Domain.Datasets;

namespace SlineBook.Domain.Policies;

/// <summary>Types, defaults and change rules of each <see cref="PolicyKind"/>.</summary>
public static class PolicyCatalog
{
    public static Type ValueType(PolicyKind kind) => kind switch
    {
        PolicyKind.InventorySystem => typeof(InventorySystem),
        PolicyKind.InventoryCosting => typeof(InventoryCostingMethod),
        PolicyKind.InventoryCostingScope => typeof(InventoryCostingScope),
        PolicyKind.VatMethod => typeof(VatMethod),
        PolicyKind.VatFilingPeriod => typeof(VatFilingPeriod),
        PolicyKind.FxOutflowRate => typeof(FxOutflowRate),
        PolicyKind.DepreciationDefault => typeof(DepreciationMethod),
        PolicyKind.CostingPeriod => typeof(CostingPeriod),
        PolicyKind.CostingMethod => typeof(CostingMethod),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static bool IsValidValue(PolicyKind kind, string? value) =>
        !string.IsNullOrEmpty(value)
        && Enum.TryParse(ValueType(kind), value, ignoreCase: false, out var parsed)
        && Enum.IsDefined(ValueType(kind), parsed!)
        && parsed!.ToString() == value;

    /// <summary>
    /// Policies that change how amounts are measured must stay consistent within a fiscal year
    /// ("nguyên tắc nhất quán"): a new value may only take effect on the first day of a fiscal year.
    /// </summary>
    public static bool RequiresFiscalYearStart(PolicyKind kind) => kind is
        PolicyKind.InventorySystem or PolicyKind.InventoryCosting or PolicyKind.InventoryCostingScope or
        PolicyKind.VatMethod or PolicyKind.VatFilingPeriod or PolicyKind.FxOutflowRate;

    /// <summary>Costing policies only matter for manufacturing and construction.</summary>
    public static bool AppliesTo(PolicyKind kind, BusinessSector sectors) => kind switch
    {
        PolicyKind.CostingPeriod or PolicyKind.CostingMethod =>
            (sectors & (BusinessSector.Manufacturing | BusinessSector.Construction)) != 0,
        _ => true,
    };
}

/// <summary>Values chosen when a dataset is created (defaults = the proposal approved on 2026-12-05).</summary>
public sealed record InitialPolicies(
    BusinessSector Sectors = BusinessSector.Trade,
    InventorySystem InventorySystem = InventorySystem.Perpetual,
    InventoryCostingMethod InventoryCosting = InventoryCostingMethod.PeriodAverage,
    InventoryCostingScope InventoryCostingScope = InventoryCostingScope.Uniform,
    VatMethod VatMethod = VatMethod.Deduction,
    VatFilingPeriod VatFilingPeriod = VatFilingPeriod.Quarterly,
    FxOutflowRate FxOutflowRate = FxOutflowRate.MovingAverage,
    DepreciationMethod DepreciationDefault = DepreciationMethod.StraightLine,
    CostingPeriod CostingPeriod = CostingPeriod.Month,
    CostingMethod CostingMethod = CostingMethod.Simple,
    int QuantityDecimals = 2,
    int UnitPriceDecimals = 0,
    int ForeignAmountDecimals = 2)
{
    public IEnumerable<(PolicyKind Kind, string Value)> Values()
    {
        yield return (PolicyKind.InventorySystem, InventorySystem.ToString());
        yield return (PolicyKind.InventoryCosting, InventoryCosting.ToString());
        yield return (PolicyKind.InventoryCostingScope, InventoryCostingScope.ToString());
        yield return (PolicyKind.VatMethod, VatMethod.ToString());
        yield return (PolicyKind.VatFilingPeriod, VatFilingPeriod.ToString());
        yield return (PolicyKind.FxOutflowRate, FxOutflowRate.ToString());
        yield return (PolicyKind.DepreciationDefault, DepreciationDefault.ToString());
        yield return (PolicyKind.CostingPeriod, CostingPeriod.ToString());
        yield return (PolicyKind.CostingMethod, CostingMethod.ToString());
    }
}

public static class PolicyRules
{
    public static bool IsValidSectorSet(BusinessSector sectors) =>
        sectors != BusinessSector.None && (sectors & ~(BusinessSector.Trade | BusinessSector.Service | BusinessSector.Manufacturing | BusinessSector.Construction)) == 0;

    /// <summary>
    /// The owner's v2 workbook marks accounts 611 and 631 as abolished ("Bãi bỏ") under TT99, and the periodic
    /// inventory system books through them.
    /// Confirmed by the owner (2026-12-05, ADR-023): TT99 has no periodic inventory system; inventory and costs are
    /// recorded directly on the inventory and cost accounts.
    /// </summary>
    public static bool IsInventorySystemAllowed(string regimeCode, InventorySystem system) =>
        system == InventorySystem.Perpetual || !string.Equals(regimeCode, "TT99", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Checks a new policy value's effective date. Returns an error message, or null when allowed.
    /// </summary>
    public static string? ValidateEffectiveDate(PolicyKind kind, DateOnly effectiveFrom, DateOnly accountingStartDate, int fiscalYearStartMonth, DateOnly? lockDate)
    {
        if (effectiveFrom < accountingStartDate)
        {
            return "Ngày hiệu lực không được trước ngày bắt đầu hạch toán.";
        }

        if (lockDate is { } locked && effectiveFrom <= locked)
        {
            return "Ngày hiệu lực phải sau ngày khóa sổ.";
        }

        if (PolicyCatalog.RequiresFiscalYearStart(kind) && FiscalYear.Containing(effectiveFrom, fiscalYearStartMonth).Start != effectiveFrom)
        {
            return "Phương pháp này chỉ được thay đổi từ ngày đầu năm tài chính (nguyên tắc nhất quán).";
        }

        return null;
    }

    /// <summary>The value in force on <paramref name="date"/>, or null when no row is effective yet.</summary>
    public static string? ValueOn(IEnumerable<AccountingPolicy> policies, PolicyKind kind, DateOnly date) =>
        policies.Where(p => p.Kind == kind && p.EffectiveFrom <= date)
            .OrderByDescending(p => p.EffectiveFrom)
            .Select(p => p.Value)
            .FirstOrDefault();
}

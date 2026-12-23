using SlineBook.Domain.Policies;

namespace SlineBook.Application.Policies;

/// <summary>A choice shown in a drop-down.</summary>
public sealed record PolicyOption<T>(T Value, string Label);

/// <summary>Vietnamese labels of business settings, shared by the WPF dialogs and the Blazor screens.</summary>
public static class PolicyTexts
{
    public static string Sector(BusinessSector sector) => sector switch
    {
        BusinessSector.Trade => "Thương mại",
        BusinessSector.Service => "Dịch vụ",
        BusinessSector.Manufacturing => "Sản xuất",
        BusinessSector.Construction => "Xây lắp",
        _ => sector.ToString(),
    };

    public static IReadOnlyList<BusinessSector> AllSectors { get; } =
        [BusinessSector.Trade, BusinessSector.Service, BusinessSector.Manufacturing, BusinessSector.Construction];

    public static string Sectors(BusinessSector sectors) =>
        string.Join(", ", AllSectors.Where(s => sectors.HasFlag(s)).Select(Sector));

    public static string Kind(PolicyKind kind) => kind switch
    {
        PolicyKind.InventorySystem => "Phương pháp hạch toán hàng tồn kho",
        PolicyKind.InventoryCosting => "Phương pháp tính giá xuất kho",
        PolicyKind.InventoryCostingScope => "Áp dụng giá xuất kho",
        PolicyKind.VatMethod => "Phương pháp tính thuế GTGT",
        PolicyKind.VatFilingPeriod => "Kỳ kê khai thuế GTGT",
        PolicyKind.FxOutflowRate => "Tỷ giá xuất ngoại tệ",
        PolicyKind.DepreciationDefault => "Phương pháp khấu hao mặc định",
        PolicyKind.CostingPeriod => "Kỳ tính giá thành",
        PolicyKind.CostingMethod => "Phương pháp tính giá thành",
        _ => kind.ToString(),
    };

    public static string Value(PolicyKind kind, string? value)
    {
        if (value is null)
        {
            return "—";
        }

        return Options(kind).FirstOrDefault(o => o.Value == value)?.Label ?? value;
    }

    /// <summary>Choices of a policy as (enum member name, label).</summary>
    public static IReadOnlyList<PolicyOption<string>> Options(PolicyKind kind) => kind switch
    {
        PolicyKind.InventorySystem => Of(InventorySystems),
        PolicyKind.InventoryCosting => Of(InventoryCostingMethods),
        PolicyKind.InventoryCostingScope => Of(InventoryCostingScopes),
        PolicyKind.VatMethod => Of(VatMethods),
        PolicyKind.VatFilingPeriod => Of(VatFilingPeriods),
        PolicyKind.FxOutflowRate => Of(FxOutflowRates),
        PolicyKind.DepreciationDefault => Of(DepreciationMethods),
        PolicyKind.CostingPeriod => Of(CostingPeriods),
        PolicyKind.CostingMethod => Of(CostingMethods),
        _ => [],
    };

    public static IReadOnlyList<PolicyOption<InventorySystem>> InventorySystems { get; } =
    [
        new(InventorySystem.Perpetual, "Kê khai thường xuyên"),
        new(InventorySystem.Periodic, "Kiểm kê định kỳ (chưa hỗ trợ)"),
    ];

    public static IReadOnlyList<PolicyOption<InventoryCostingMethod>> InventoryCostingMethods { get; } =
    [
        new(InventoryCostingMethod.PeriodAverage, "Bình quân cuối kỳ"),
        new(InventoryCostingMethod.MovingAverage, "Bình quân tức thời"),
        new(InventoryCostingMethod.Fifo, "Nhập trước xuất trước (chưa hỗ trợ)"),
        new(InventoryCostingMethod.SpecificIdentification, "Đích danh (chưa hỗ trợ)"),
    ];

    public static IReadOnlyList<PolicyOption<InventoryCostingScope>> InventoryCostingScopes { get; } =
    [
        new(InventoryCostingScope.Uniform, "Một phương pháp cho mọi vật tư hàng hóa"),
        new(InventoryCostingScope.PerItem, "Cho phép đặt riêng theo từng vật tư hàng hóa (chưa hỗ trợ)"),
    ];

    public static IReadOnlyList<PolicyOption<VatMethod>> VatMethods { get; } =
    [
        new(VatMethod.Deduction, "Khấu trừ"),
        new(VatMethod.DirectOnRevenue, "Trực tiếp trên doanh thu"),
    ];

    public static IReadOnlyList<PolicyOption<VatFilingPeriod>> VatFilingPeriods { get; } =
    [
        new(VatFilingPeriod.Monthly, "Tháng"),
        new(VatFilingPeriod.Quarterly, "Quý"),
    ];

    public static IReadOnlyList<PolicyOption<FxOutflowRate>> FxOutflowRates { get; } =
    [
        new(FxOutflowRate.MovingAverage, "Bình quân gia quyền di động"),
        new(FxOutflowRate.SpecificIdentification, "Đích danh"),
    ];

    public static IReadOnlyList<PolicyOption<DepreciationMethod>> DepreciationMethods { get; } =
    [
        new(DepreciationMethod.StraightLine, "Đường thẳng"),
        new(DepreciationMethod.DecliningBalance, "Số dư giảm dần có điều chỉnh"),
        new(DepreciationMethod.UnitsOfProduction, "Theo số lượng, khối lượng sản phẩm"),
    ];

    public static IReadOnlyList<PolicyOption<CostingPeriod>> CostingPeriods { get; } =
    [
        new(CostingPeriod.Month, "Tháng"),
        new(CostingPeriod.Quarter, "Quý"),
        new(CostingPeriod.Year, "Năm"),
    ];

    public static IReadOnlyList<PolicyOption<CostingMethod>> CostingMethods { get; } =
    [
        new(CostingMethod.Simple, "Giản đơn"),
        new(CostingMethod.Coefficient, "Hệ số"),
        new(CostingMethod.Ratio, "Tỷ lệ"),
        new(CostingMethod.JobOrder, "Theo đơn hàng"),
        new(CostingMethod.Project, "Theo công trình, hạng mục"),
    ];

    public static string Nature(Domain.Accounts.BalanceNature nature) => nature switch
    {
        Domain.Accounts.BalanceNature.Debit => "Dư Nợ",
        Domain.Accounts.BalanceNature.Credit => "Dư Có",
        Domain.Accounts.BalanceNature.Both => "Lưỡng tính",
        _ => "Không có số dư",
    };

    public static string Category(Domain.Accounts.AccountCategory category) => category switch
    {
        Domain.Accounts.AccountCategory.Asset => "Tài sản",
        Domain.Accounts.AccountCategory.Liability => "Nợ phải trả",
        Domain.Accounts.AccountCategory.Equity => "Vốn chủ sở hữu",
        _ => "Doanh thu, chi phí & KQKD",
    };

    public static string Origin(Domain.Accounts.AccountOrigin origin) => origin switch
    {
        Domain.Accounts.AccountOrigin.Regime => "Theo chế độ",
        Domain.Accounts.AccountOrigin.Suggested => "Gợi ý (tự chi tiết)",
        _ => "Doanh nghiệp tự mở",
    };

    private static List<PolicyOption<string>> Of<T>(IReadOnlyList<PolicyOption<T>> options)
        where T : struct, Enum =>
        options.Select(o => new PolicyOption<string>(o.Value.ToString(), o.Label)).ToList();
}

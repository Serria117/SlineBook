namespace SlineBook.Domain.Policies;

/// <summary>Lĩnh vực hoạt động (decision Q4, 2026-12-05: exactly these four, several may be chosen).</summary>
[Flags]
public enum BusinessSector
{
    None = 0,

    /// <summary>Thương mại.</summary>
    Trade = 1,

    /// <summary>Dịch vụ.</summary>
    Service = 2,

    /// <summary>Sản xuất.</summary>
    Manufacturing = 4,

    /// <summary>Xây lắp.</summary>
    Construction = 8,
}

/// <summary>Phương pháp hạch toán hàng tồn kho.</summary>
public enum InventorySystem
{
    /// <summary>Kê khai thường xuyên.</summary>
    Perpetual = 1,

    /// <summary>Kiểm kê định kỳ (uses accounts 611/631).</summary>
    Periodic = 2,
}

/// <summary>Phương pháp tính giá xuất kho (decision Q1: these four only).</summary>
public enum InventoryCostingMethod
{
    /// <summary>Bình quân cuối kỳ.</summary>
    PeriodAverage = 1,

    /// <summary>Bình quân tức thời (sau mỗi lần nhập).</summary>
    MovingAverage = 2,

    /// <summary>Nhập trước xuất trước.</summary>
    Fifo = 3,

    /// <summary>Đích danh.</summary>
    SpecificIdentification = 4,
}

/// <summary>One costing method for every item, or a method per item (decision Q2: per item allowed).</summary>
public enum InventoryCostingScope
{
    Uniform = 1,
    PerItem = 2,
}

/// <summary>Phương pháp tính thuế GTGT.</summary>
public enum VatMethod
{
    /// <summary>Khấu trừ.</summary>
    Deduction = 1,

    /// <summary>Trực tiếp trên doanh thu (rates configured per industry group, decision Q5).</summary>
    DirectOnRevenue = 2,
}

/// <summary>Kỳ kê khai thuế GTGT.</summary>
public enum VatFilingPeriod
{
    Monthly = 1,
    Quarterly = 2,
}

/// <summary>Tỷ giá xuất ngoại tệ.</summary>
public enum FxOutflowRate
{
    /// <summary>Bình quân gia quyền di động.</summary>
    MovingAverage = 1,

    /// <summary>Đích danh.</summary>
    SpecificIdentification = 2,
}

/// <summary>Default depreciation method suggested for new fixed assets.</summary>
public enum DepreciationMethod
{
    /// <summary>Đường thẳng.</summary>
    StraightLine = 1,

    /// <summary>Số dư giảm dần có điều chỉnh.</summary>
    DecliningBalance = 2,

    /// <summary>Theo số lượng, khối lượng sản phẩm.</summary>
    UnitsOfProduction = 3,
}

/// <summary>Kỳ tính giá thành.</summary>
public enum CostingPeriod
{
    Month = 1,
    Quarter = 2,
    Year = 3,
}

/// <summary>Phương pháp tính giá thành.</summary>
public enum CostingMethod
{
    /// <summary>Giản đơn.</summary>
    Simple = 1,

    /// <summary>Hệ số.</summary>
    Coefficient = 2,

    /// <summary>Tỷ lệ.</summary>
    Ratio = 3,

    /// <summary>Theo đơn hàng.</summary>
    JobOrder = 4,

    /// <summary>Theo công trình, hạng mục.</summary>
    Project = 5,
}

/// <summary>The accounting policies stored with an effective date in <c>accounting_policy</c>.</summary>
public enum PolicyKind
{
    InventorySystem = 1,
    InventoryCosting = 2,
    InventoryCostingScope = 3,
    VatMethod = 4,
    VatFilingPeriod = 5,
    FxOutflowRate = 6,
    DepreciationDefault = 7,
    CostingPeriod = 8,
    CostingMethod = 9,
}

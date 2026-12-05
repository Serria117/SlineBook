namespace SlineBook.UI;

/// <summary>Vietnamese texts of the Blazor screens and components, kept in one place.</summary>
public static class UiText
{
    public const string GroupBusiness = "Nghiệp vụ";
    public const string GroupReportsSystem = "Báo cáo & hệ thống";

    public const string MenuBusiness = "Nghiệp vụ";
    public const string MenuReports = "Báo cáo";
    public const string MenuUtilities = "Tiện ích";

    public const string Dashboard = "Tổng quan";
    public const string Cash = "Tiền mặt";
    public const string Bank = "Tiền gửi";
    public const string Purchase = "Mua hàng";
    public const string Sales = "Bán hàng";
    public const string EInvoice = "Hóa đơn điện tử";
    public const string Inventory = "Kho";
    public const string Tools = "Công cụ dụng cụ";
    public const string FixedAssets = "Tài sản cố định";
    public const string Payroll = "Tiền lương";
    public const string Tax = "Thuế";
    public const string Costing = "Giá thành";
    public const string GeneralLedger = "Tổng hợp";
    public const string Reports = "Báo cáo";
    public const string Catalogs = "Danh mục";
    public const string System = "Hệ thống";
    public const string UiGallery = "Mẫu giao diện";
    public const string ChartOfAccounts = "Hệ thống tài khoản";
    public const string Options = "Tùy chọn";

    public const string UnderConstruction = "Đang phát triển";
    public const string UnderConstructionDetail = "Phân hệ này sẽ được xây dựng ở các đợt sau.";
    public const string NoData = "Chưa có dữ liệu";
    public const string NoDataYet = "Chưa có dữ liệu cho tới khi có phân hệ chứng từ.";
    public const string Loading = "Đang tải…";
    public const string ScreenError = "Màn hình gặp lỗi. Đóng tab và mở lại; chi tiết đã được ghi vào log.";

    public const string Ok = "Đồng ý";
    public const string Cancel = "Hủy";
    public const string Close = "Đóng";
    public const string Rows = "dòng";
    public const string Save = "Lưu";
    public const string Saved = "Đã lưu.";
    public const string Edit = "Sửa";
    public const string Change = "Đổi…";
    public const string Reload = "Tải lại";
    public const string All = "Tất cả";
    public const string Status = "Trạng thái";
    public const string InUseStatus = "Đang sử dụng";
    public const string Inactive = "Ngừng sử dụng";
    public const string Deactivate = "Ngừng sử dụng";
    public const string Reactivate = "Sử dụng lại";
    public const string Code = "Mã";
    public const string Note = "Ghi chú";

    // Hệ thống tài khoản (P3)
    public const string AccountsUnit = "tài khoản";
    public const string InUse = "đang sử dụng";
    public const string AddDetailAccount = "Thêm TK chi tiết";
    public const string RenameAccount = "Đổi tên";
    public const string SearchAccounts = "Tìm số hiệu hoặc tên tài khoản…";
    public const string ShowInactive = "Hiện tài khoản ngừng sử dụng";
    public const string NoAccounts = "Chưa có hệ thống tài khoản";
    public const string NoAccountsDetail = "Dữ liệu này chưa được nâng cấp. Mở lại dữ liệu để cập nhật hệ thống tài khoản theo chế độ kế toán.";
    public const string AccountNumber = "Số hiệu";
    public const string AccountName = "Tên tài khoản";
    public const string BalanceNature = "Tính chất số dư";
    public const string Origin = "Nguồn gốc";
    public const string ParentAccount = "Tài khoản cha";
    public const string DetailNumberHint = "Bắt đầu bằng {0} và dài hơn, chỉ gồm chữ số.";
    public const string AccountAdded = "Đã thêm tài khoản {0}.";

    // Tùy chọn (P3)
    public const string OptionsSubtitle = "Hồ sơ nghiệp vụ, phương pháp kế toán theo ngày hiệu lực, tỷ lệ % GTGT trực tiếp";
    public const string BusinessProfile = "Hồ sơ nghiệp vụ";
    public const string Sectors = "Lĩnh vực hoạt động";
    public const string AccountingCurrency = "Đồng tiền hạch toán";
    public const string CurrencyHint = "Đợt 1 chỉ hạch toán bằng VND.";
    public const string Regime = "Chế độ kế toán";
    public const string AccountingStart = "Ngày bắt đầu hạch toán";
    public const string QuantityDecimals = "Số lẻ số lượng";
    public const string UnitPriceDecimals = "Số lẻ đơn giá";
    public const string ForeignAmountDecimals = "Số lẻ ngoại tệ";
    public const string AccountingPolicies = "Phương pháp kế toán";
    public const string PoliciesHint = "Giá trị đang áp dụng tại ngày {0}. Mỗi lần đổi được lưu lịch sử theo ngày hiệu lực.";
    public const string Setting = "Thiết lập";
    public const string CurrentValue = "Đang áp dụng";
    public const string NewValue = "Giá trị mới";
    public const string History = "Lịch sử";
    public const string EffectiveFrom = "Hiệu lực từ";
    public const string EffectiveTo = "Hết hiệu lực";
    public const string FiscalYearStartOnly = "Chỉ đổi được từ ngày đầu năm tài chính (nguyên tắc nhất quán).";
    public const string NotForSectors = "không áp dụng cho lĩnh vực hiện tại";
    public const string VatDirectRates = "Tỷ lệ % GTGT trực tiếp trên doanh thu";
    public const string VatDirectRatesHint = "Tự cấu hình theo nhóm ngành nghề và nghiệp vụ phát sinh. Phần mềm không điền sẵn tỷ lệ; hãy đối chiếu văn bản pháp luật hiện hành.";
    public const string AddRateGroup = "Thêm nhóm";
    public const string EditRateGroup = "Sửa nhóm";
    public const string RateGroupName = "Nhóm ngành nghề / nghiệp vụ";
    public const string RatePercent = "Tỷ lệ %";
    public const string NoRateGroups = "Chưa có nhóm tỷ lệ";
    public const string NoRateGroupsDetail = "Chỉ cần khai báo khi doanh nghiệp tính thuế GTGT trực tiếp trên doanh thu.";
}

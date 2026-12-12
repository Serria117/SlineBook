using SlineBook.Domain.Vouchers;

namespace SlineBook.UI.Pages;

public static class AccountRulesPageTexts
{
    public const string Title = "Tài khoản theo loại chứng từ";
    public const string Subtitle = "Tài khoản được chọn trên từng loại chứng từ, dùng chung cho mọi đơn vị. Chỉ quản trị hệ thống được sửa.";
    public const string VoucherType = "Loại chứng từ";
    public const string Side = "Tài khoản áp dụng";
    public const string Prefixes = "Đầu số tài khoản";
    public const string State = "Trạng thái";
    public const string IsDefault = "Mặc định";
    public const string IsCustom = "Đã sửa";
    public const string EditTitle = "Tài khoản dùng cho {0}";
    public const string AddLabel = "Thêm đầu số";
    public const string AddPlaceholder = "Ví dụ 3388, rồi nhấn Enter";
    public const string Add = "Thêm";
    public const string Remove = "Bỏ đầu số {0}";
    public const string Matches = "Tài khoản khớp trong bộ dữ liệu đang mở ({0})";
    public const string Unmatched = "Đầu số không khớp tài khoản nào trong bộ dữ liệu đang mở: {0}.";
    public const string FixedRevenue = "TK 511 của TT99 luôn dùng được cho bán hàng.";
    public const string RestoreDefault = "Khôi phục mặc định";
    public const string Saved = "Đã lưu danh sách tài khoản.";

    public static string Name(AccountRuleKind kind) => kind switch
    {
        AccountRuleKind.PurchaseGoods => "Mua hàng hóa",
        AccountRuleKind.PurchaseFixedAsset => "Mua tài sản cố định",
        AccountRuleKind.PurchaseServices => "Mua dịch vụ",
        AccountRuleKind.SalesGoods => "Bán hàng hóa",
        AccountRuleKind.SalesServices => "Bán dịch vụ",
        AccountRuleKind.CashReceipt => "Phiếu thu",
        AccountRuleKind.CashPayment => "Phiếu chi",
        AccountRuleKind.BankCredit => "Báo có",
        _ => "Báo nợ",
    };

    public static string SideName(AccountRuleKind kind) => kind switch
    {
        AccountRuleKind.PurchaseGoods or AccountRuleKind.PurchaseFixedAsset or AccountRuleKind.PurchaseServices => "TK Nợ trên dòng hàng",
        AccountRuleKind.SalesGoods or AccountRuleKind.SalesServices => "TK doanh thu trên dòng hàng",
        AccountRuleKind.CashReceipt or AccountRuleKind.BankCredit => "TK Có đối ứng",
        _ => "TK Nợ đối ứng",
    };
}

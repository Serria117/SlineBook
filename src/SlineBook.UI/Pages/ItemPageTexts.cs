using SlineBook.Domain.Catalogs;

namespace SlineBook.UI;

/// <summary>Texts of the goods and materials catalog and its dialog.</summary>
public static class ItemPageTexts
{
    public const string PageTitle = "Hàng hóa, vật tư, dịch vụ";
    public const string NewTitle = "Thêm hàng hóa, vật tư, dịch vụ";
    public const string EditTitle = "Sửa hàng hóa, vật tư, dịch vụ";
    public const string ViewTitle = "Xem hàng hóa, vật tư, dịch vụ";
    public const string Kind = "Loại";
    public const string Unit = "ĐVT";
    public const string UnitPlaceholder = "Chọn đơn vị tính...";
    public const string QuickCreateUnit = "Thêm đơn vị tính";
    public const string PurchaseAccount = "TK mua mặc định";
    public const string SalesAccount = "TK bán mặc định";
    public const string DefaultVatRate = "Thuế suất GTGT mặc định (%)";
    public const string PickValidAccount = "Tài khoản mặc định không hợp lệ. Hãy chọn từ danh sách.";
    public const string SearchPlaceholder = "Tìm theo mã, tên hàng...";
    public const string NoItems = "Chưa có hàng hóa";
    public const string NoItemsDetail = "Bấm \"Thêm mới\" để tạo hàng hóa, vật tư hoặc dịch vụ đầu tiên.";
    public const string ConfirmDelete = "Xóa hàng hóa \"{0}\"?";
    public const string Deleted = "Đã xóa hàng hóa {0}";
    public const string Created = "Đã thêm hàng hóa {0}";
    public const string Quantity = "Số lượng";
    public const string UnitPrice = "Đơn giá";
    public const string BuildVatRows = "Tạo dòng thuế từ hàng hóa";
    public const string NoVatRates = "Chưa có dòng hàng nào có thuế suất mặc định để tạo dòng thuế.";
    public const string Count = "mặt hàng";

    public static string KindName(ItemKind kind) => kind switch
    {
        ItemKind.Goods => "Hàng hóa",
        ItemKind.Material => "Nguyên vật liệu",
        ItemKind.Tool => "Công cụ dụng cụ",
        ItemKind.FinishedProduct => "Thành phẩm",
        ItemKind.Service => "Dịch vụ",
        _ => kind.ToString(),
    };
}

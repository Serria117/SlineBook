using SlineBook.Domain.EInvoices;

namespace SlineBook.UI;

/// <summary>Texts of the page that lists what was remembered from imported invoices.</summary>
public static class EInvoiceMemoryTexts
{
    public const string Title = "Ghi nhớ khớp hóa đơn";
    public const string Subtitle = "Lựa chọn đã lưu khi lập chứng từ từ hóa đơn; dùng để điền sẵn lần sau.";
    public const string Lines = "Theo dòng hàng";
    public const string Partners = "Theo đối tượng";
    public const string SearchPlaceholder = "Tìm theo đối tượng, mã, tên hàng";
    public const string Direction = "Chiều";
    public const string Partner = "Đối tượng";
    public const string Key = "Khớp theo";
    public const string LastName = "Tên trên hóa đơn";
    public const string Unit = "ĐVT";
    public const string Item = "Mặt hàng";
    public const string NoItem = "(chỉ ghi tài khoản)";
    public const string Account = "Tài khoản";
    public const string Factor = "Hệ số";
    public const string Retail = "Khách lẻ";
    public const string Collapse = "Gộp một dòng";
    public const string Edit = "Sửa";
    public const string EditTitle = "Sửa dòng ghi nhớ";
    public const string Save = "Lưu";
    public const string Empty = "Chưa có gì được ghi nhớ.";
    public const string ConfirmDelete = "Quên lựa chọn này? Lần sau phải chọn lại.";

    public static string DirectionName(EInvoiceDirection direction) => direction == EInvoiceDirection.Sale ? "Bán ra" : "Mua vào";

    public const string ItemHint = "Để trống nếu dòng này chỉ ghi tài khoản.";

    public static string Match(ItemMatchKey kind, string key, string unit)
    {
        var by = kind == ItemMatchKey.Code ? "Khớp theo mã " + key : "Khớp theo tên";
        return unit.Length == 0 ? by : by + " · ĐVT " + unit;
    }
}

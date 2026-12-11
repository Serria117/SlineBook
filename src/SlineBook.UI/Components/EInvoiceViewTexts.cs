using SlineBook.Domain.EInvoices;

namespace SlineBook.UI.Components;

internal static class EInvoiceViewTexts
{
    public const string Seller = "Đơn vị bán hàng";
    public const string Buyer = "Đơn vị mua hàng";
    public const string Name = "Tên đơn vị";
    public const string TaxCode = "Mã số thuế";
    public const string Address = "Địa chỉ";
    public const string InvoiceDate = "Ngày hóa đơn";
    public const string PaymentMethod = "Hình thức thanh toán";
    public const string Nature = "Tính chất";
    public const string Rate = "Thuế suất";
    public const string BeforeTaxByRate = "Tổng tiền chưa thuế";
    public const string TaxByRate = "Tổng tiền thuế";
    public const string Goods = "Cộng tiền hàng";
    public const string Tax = "Tiền thuế GTGT";
    public const string TradeDiscount = "Chiết khấu thương mại";
    public const string DiscountIncluded = "(đã trừ vào tiền hàng)";
    public const string Fee = "Phí, lệ phí";
    public const string Total = "Tổng cộng thanh toán";
    public const string InWords = "Số tiền viết bằng chữ";
    public const string Dong = "đồng";

    public static string NatureName(int? nature) => nature switch
    {
        EInvoiceLineNature.Promotion => "Khuyến mại",
        EInvoiceLineNature.CommercialDiscount => "Chiết khấu thương mại",
        EInvoiceLineNature.Note => "Ghi chú, diễn giải",
        null => string.Empty,
        _ => "Hàng hóa, dịch vụ",
    };
}

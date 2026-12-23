namespace SlineBook.UI;

/// <summary>Texts of the purchase and sales invoice form.</summary>
public static class InvoiceTexts
{
    public const string Supplier = "Nhà cung cấp";
    public const string Customer = "Khách hàng";
    public const string InvoiceDate = "Ngày hóa đơn";
    public const string OriginalInvoice = "Hóa đơn gốc";
    public const string Reason = "Lý do giảm trừ";
    public const string PurchaseKindAll = "Tất cả loại";
    public const string PurchaseKindColumn = "Loại";
    public const string PurchaseKindLabel = "Loại chứng từ";
    public const string PurchaseKindGoods = "Mua hàng hóa";
    public const string PurchaseKindServices = "Mua dịch vụ";
    public const string SalesKindGoods = "Bán hàng hóa";
    public const string SalesKindServices = "Bán dịch vụ";
    public const string ReasonDiscount = "Chiết khấu thương mại";
    public const string ReasonReturn = "Hàng bán / hàng mua bị trả lại";
    public const string ReasonAllowance = "Giảm giá";
    public const string ReasonCorrection = "Hóa đơn gốc lập sai";
    public const string PickOriginal = "Chọn hóa đơn gốc đã ghi sổ.";
    public const string PurchaseReturnAccount = "TK có (để trống = TK của hóa đơn gốc)";
    public const string SalesReturnAccount = "TK nợ (để trống = TK giảm trừ doanh thu)";
    public const string FixedAsset = "Mua tài sản cố định (thuế vào TK 1332)";
    public const string PurchaseLines = "Hàng hóa, dịch vụ, chi phí mua vào";
    public const string SalesLines = "Hàng hóa, dịch vụ bán ra";
    public const string PurchaseAccount = "TK nợ (chi phí, tài sản)";
    public const string SalesAccount = "TK có (doanh thu)";
    public const string Payment = "Thanh toán ngay";
    public const string PaymentMethod = "Hình thức";
    public const string PaymentNone = "Chưa thanh toán (ghi nợ)";
    public const string PaymentCash = "Tiền mặt";
    public const string PaymentBank = "Chuyển khoản";
    public const string PaymentAmount = "Số tiền thanh toán";
    public const string BankAccount = "Tài khoản ngân hàng";
    public const string EstimatedCost = "Giá vốn là số tạm tính theo tồn kho hiện tại, số chính thức được tính khi ghi sổ.";
    public const string PaymentHint = "Hệ thống tự lập phiếu thu/chi kèm hóa đơn và gạch nợ khi ghi sổ; phần còn lại là công nợ.";
    public const string GoodsTotal = "Cộng tiền hàng";
    public const string VatTotal = "Tiền thuế";
    public const string GrandTotal = "Tổng thanh toán";
    public const string Remaining = "Còn nợ";
    public const string SummaryTitle = "Tổng hợp thanh toán";
    public const string LineTotal = "Thành tiền";
    public const string DiscountRate = "% CK";
    public const string DiscountAmount = "Tiền CK";
    public const string NetAmount = "Tiền sau CK";
    public const string Discount = "Chiết khấu";
    public const string DiscountInvalid = "Dòng {0}: chiết khấu phải từ 0 đến nhỏ hơn thành tiền.";
    public const string PickPartner = "Chọn nhà cung cấp hoặc khách hàng trong danh sách.";
    public const string NeedDates = "Nhập ngày chứng từ và ngày hạch toán.";
    public const string NeedLine = "Nhập ít nhất một dòng hàng hóa, dịch vụ.";
    public const string NeedBank = "Chọn tài khoản ngân hàng để thanh toán.";
    public const string PaymentTooHigh = "Số tiền thanh toán không được vượt tổng thanh toán.";
    public const string ReturnRemaining = "Còn trả được";
    public const string ReturnQuantity = "Số lượng trả";
    public const string ReturnNeedQuantity = "Dòng {0}: nhập số lượng trả.";
    public const string ReturnTooMany = "Dòng {0}: số lượng trả vượt số còn trả được ({1:#,##0.####}).";
}

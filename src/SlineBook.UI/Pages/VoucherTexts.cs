using SlineBook.Domain.Vouchers;

namespace SlineBook.UI;

/// <summary>Texts shared by the voucher list and form.</summary>
public static class VoucherPageTexts
{
    public const string Search = "Tìm theo số, diễn giải, đối tượng…";
    public const string Number = "Số chứng từ";
    public const string VoucherDate = "Ngày chứng từ";
    public const string PostingDate = "Ngày hạch toán";
    public const string Description = "Diễn giải";
    public const string Partner = "Đối tượng";
    public const string Amount = "Số tiền";
    public const string DebitAccount = "TK Nợ";
    public const string CreditAccount = "TK Có";
    public const string Lines = "Định khoản";
    public const string AddLine = "+ Thêm dòng";
    public const string Draft = "Lưu tạm";
    public const string Posted = "Đã ghi sổ";
    public const string Add = "+ Thêm chứng từ";
    public const string Post = "Ghi sổ";
    public const string SaveDraft = "Lưu nháp";
    public const string ContinueEntry = "Tiếp tục nhập";
    public const string Unpost = "Bỏ ghi sổ";
    public const string Preview = "Bút toán sẽ ghi sổ";
    public const string History = "Lịch sử";
    public const string Empty = "Chưa có chứng từ";
    public const string EmptyDetail = "Bấm \"Thêm chứng từ\" để nhập chứng từ đầu tiên.";
    public const string Total = "Tổng cộng";
    public const string AutoNumber = "Để trống: tự đánh số";
    public const string NewTitle = "Chứng từ mới";
    public const string Saved = "Đã lưu chứng từ {0}";
    public const string PostedToast = "Đã ghi sổ chứng từ {0}";
    public const string UnpostedToast = "Đã bỏ ghi sổ chứng từ {0}";
    public const string ConfirmDelete = "Xóa chứng từ {0}?";
    public const string ViewTooltip = "Xem chứng từ (chỉ đọc nếu đã ghi sổ)";
    public const string EditTooltip = "Bỏ ghi sổ và sửa chứng từ";
    public const string RepostedToast = "Không lưu thay đổi, chứng từ {0} đã được ghi sổ lại";
    public const string RepostFailed = "Không ghi sổ lại được chứng từ {0}:\n{1}\n\nVẫn đóng và để chứng từ ở trạng thái lưu tạm?";
    public const string ConfirmUnpost = "Bỏ ghi sổ chứng từ {0}? Các bút toán trong sổ cái sẽ bị xóa.";
    public const string ConfirmWarnings = "Chứng từ có cảnh báo:\n{0}\n\nVẫn ghi sổ?";
    public const string Locked = "Chứng từ đã ghi sổ, bỏ ghi sổ để sửa.";
    public const string PickAccount = "Dòng {0}: chọn tài khoản trong danh sách.";
    public const string PickPartner = "Dòng {0}: chọn đối tượng trong danh sách.";
    public const string NeedAmount = "Dòng {0}: nhập số tiền lớn hơn 0.";

    public static string TypeName(VoucherType type) => type switch
    {
        VoucherType.PurchaseInvoice => "Chứng từ mua hàng",
        VoucherType.SalesInvoice => "Hóa đơn bán hàng",
        VoucherType.CashReceipt => "Phiếu thu",
        VoucherType.CashPayment => "Phiếu chi",
        VoucherType.BankCredit => "Báo có",
        VoucherType.BankDebit => "Báo nợ",
        VoucherType.General => "Chứng từ nghiệp vụ khác",
        VoucherType.Offset => "Bù trừ công nợ",
        VoucherType.Opening => "Số dư đầu kỳ",
        VoucherType.VatDirectClosing => "Tính thuế GTGT trực tiếp",
        VoucherType.VatClosing => "Kết chuyển thuế GTGT",
        VoucherType.ProfitClosing => "Kết chuyển lãi lỗ",
        VoucherType.ProfitCarryForward => "Chuyển lợi nhuận năm trước",
        VoucherType.PurchaseAdjustment => "Giảm giá, trả lại hàng mua",
        VoucherType.SalesAdjustment => "Giảm trừ doanh thu",
        VoucherType.StockReceipt => "Phiếu nhập kho khác",
        VoucherType.StockIssue => "Phiếu xuất kho khác",
        VoucherType.StockTransfer => "Phiếu chuyển kho",
        _ => type.ToString(),
    };
}

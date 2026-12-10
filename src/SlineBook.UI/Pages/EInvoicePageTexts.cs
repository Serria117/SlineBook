using SlineBook.Application.EInvoices;
using SlineBook.Domain.EInvoices;

namespace SlineBook.UI;

/// <summary>Texts of the e-invoice inbox.</summary>
public static class EInvoicePageTexts
{
    public const string Title = "Hộp thư hóa đơn";
    public const string Subtitle = "hóa đơn mua vào";
    public const string Import = "Nạp XML/ZIP";
    public const string FileFilter = "Hóa đơn điện tử (*.xml;*.zip)|*.xml;*.zip";
    public const string SearchPlaceholder = "Tìm theo số, ký hiệu, MST, tên người bán";
    public const string From = "Từ ngày";
    public const string To = "đến ngày";
    public const string ShowIgnored = "Hiện hóa đơn đã bỏ qua";
    public const string Empty = "Chưa có hóa đơn";
    public const string EmptyDetail = "Bấm \"Nạp XML/ZIP\" để đưa hóa đơn mua vào hộp thư.";
    public const string Date = "Ngày hóa đơn";
    public const string Series = "Ký hiệu";
    public const string Number = "Số";
    public const string Seller = "Người bán";
    public const string TaxCode = "MST";
    public const string Address = "Địa chỉ";
    public const string Payment = "Hình thức thanh toán";
    public const string BeforeTax = "Tiền hàng";
    public const string Tax = "Tiền thuế";
    public const string Fee = "Phí, lệ phí";
    public const string Total = "Tổng thanh toán";
    public const string Notes = "Lưu ý";
    public const string Ready = "Hợp lệ";
    public const string Ignored = "Đã bỏ qua";
    public const string Ignore = "Bỏ qua";
    public const string Restore = "Khôi phục";
    public const string EnteredOn = "Đã có trên chứng từ {0}";
    public const string ImportSummary = "Đã nạp {0} hóa đơn mới, {1} hóa đơn đã có từ trước, {2} tệp không nhận.";
    public const string RejectedTitle = "Tệp không nhận";
    public const string File = "Tệp";
    public const string Reason = "Lý do";
    public const string ConfirmDelete = "Xóa hóa đơn số {0} khỏi hộp thư? Có thể nạp lại từ tệp.";
    public const string DetailTitle = "Hóa đơn {0} số {1}";
    public const string LineNo = "STT";
    public const string ItemCode = "Mã trên hóa đơn";
    public const string ItemName = "Tên hàng hóa, dịch vụ";
    public const string Unit = "ĐVT";
    public const string Quantity = "Số lượng";
    public const string UnitPrice = "Đơn giá";
    public const string Discount = "Chiết khấu";
    public const string Amount = "Thành tiền";
    public const string Rate = "Thuế suất";

    public const string ReviewTitle = "Lập chứng từ từ hóa đơn";
    public const string MakeVoucher = "Lập chứng từ";
    public const string Link = "Liên kết";
    public const string Linked = "Đã gắn chứng từ {0}";
    public const string LinkDone = "Đã gắn hóa đơn với chứng từ.";
    public const string Partner = "Nhà cung cấp";
    public const string CreatePartner = "Tạo đối tượng mới từ hóa đơn";
    public const string PartnerName = "Tên đối tượng";
    public const string PostingDate = "Ngày hạch toán";
    public const string PeriodMoved = "Kỳ của hóa đơn đã khóa sổ, ngày được chuyển sang kỳ mở.";
    public const string Warehouse = "Kho nhập (dòng hàng hóa)";
    public const string NoWarehouse = "Không qua kho";
    public const string Collapse = "Gộp cả hóa đơn thành một dòng";
    public const string Description = "Diễn giải";
    public const string Account = "TK Nợ";
    public const string Mode = "Cách ghi";
    public const string ModeAccount = "Chỉ ghi tài khoản";
    public const string ModeExisting = "Mặt hàng có sẵn";
    public const string ModeNew = "Tạo mặt hàng mới";
    public const string Item = "Mặt hàng";
    public const string Factor = "Hệ số";
    public const string NewCode = "Mã hàng";
    public const string NameChanged = "Tên khác lần trước";
    public const string HasSuggestions = "Có mặt hàng gần giống, chọn \"Mặt hàng có sẵn\" để xem.";
    public const string Skipped = "Bỏ qua {0} dòng không có tiền (khuyến mại, 0 đồng).";
    public const string CreateDrafts = "Tạo chứng từ nháp";
    public const string Created = "Đã tạo chứng từ nháp {0}.";
    public const string PickPartner = "Chọn nhà cung cấp, hoặc đánh dấu tạo mới.";
    public const string PickDate = "Nhập ngày hạch toán.";
    public const string PickAccount = "Chọn TK Nợ cho mọi dòng.";
    public const string PickItem = "Chọn mặt hàng cho các dòng \"Mặt hàng có sẵn\".";

    public static string PartnerHint(EInvoiceMatch match, int candidates) => match switch
    {
        EInvoiceMatch.Remembered => "Theo lần nhập trước.",
        EInvoiceMatch.TaxCode => "Trùng mã số thuế.",
        EInvoiceMatch.SeveralTaxCode => $"Có {candidates} đối tượng trùng mã số thuế, hãy chọn một.",
        EInvoiceMatch.Branch => "Có đối tượng cùng 10 số đầu (chi nhánh hoặc công ty mẹ). Chọn đối tượng đó hoặc tạo mới.",
        _ => "Chưa có đối tượng nào mang mã số thuế này.",
    };

    public static string? MatchBadge(EInvoiceMatch match) => match switch
    {
        EInvoiceMatch.Remembered => "Đã ghi nhớ",
        EInvoiceMatch.SameName => "Trùng tên, hãy xem",
        _ => null,
    };

    public static string Nature(int? nature) => nature switch
    {
        EInvoiceLineNature.Promotion => "Khuyến mại",
        EInvoiceLineNature.CommercialDiscount => "Chiết khấu",
        EInvoiceLineNature.Note => "Ghi chú",
        _ => string.Empty,
    };

    public static IEnumerable<string> Issues(EInvoiceIssues issues, EInvoiceRelation relation)
    {
        if (issues.HasFlag(EInvoiceIssues.Replaced))
        {
            yield return "Đã bị thay thế";
        }

        if (issues.HasFlag(EInvoiceIssues.RelatedInvoice))
        {
            yield return relation == EInvoiceRelation.Replacement ? "Hóa đơn thay thế" : "Hóa đơn điều chỉnh";
        }

        if (issues.HasFlag(EInvoiceIssues.TotalsMismatch))
        {
            yield return "Lệch tổng tiền";
        }

        if (issues.HasFlag(EInvoiceIssues.ForeignCurrency))
        {
            yield return "Ngoại tệ";
        }

        if (issues.HasFlag(EInvoiceIssues.UnknownVatRate))
        {
            yield return "Thuế suất lạ";
        }

        if (issues.HasFlag(EInvoiceIssues.ZeroAmountLine))
        {
            yield return "Có dòng 0 đồng";
        }

        if (issues.HasFlag(EInvoiceIssues.HasFees))
        {
            yield return "Có phí, lệ phí";
        }
    }
}

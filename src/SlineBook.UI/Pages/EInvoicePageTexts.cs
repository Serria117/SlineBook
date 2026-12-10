using SlineBook.Application.EInvoices;
using SlineBook.Domain.EInvoices;

namespace SlineBook.UI;

/// <summary>Texts of the e-invoice inbox.</summary>
public static class EInvoicePageTexts
{
    public const string Title = "Hộp thư hóa đơn";
    public const string Import = "Nạp hóa đơn";
    public const string FileFilter = "Hóa đơn: XML, ZIP, Excel SlineEtax|*.xml;*.zip;*.xlsx";
    public const string From = "Từ ngày";
    public const string To = "đến ngày";
    public const string ShowIgnored = "Hiện hóa đơn đã bỏ qua";
    public const string Empty = "Chưa có hóa đơn";
    public const string EmptyDetail = "Bấm \"Nạp hóa đơn\" (XML, ZIP hoặc Excel SlineEtax) để đưa hóa đơn vào hộp thư.";
    public const string Date = "Ngày hóa đơn";
    public const string Series = "Ký hiệu";
    public const string Number = "Số";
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
    public const string ImportSummary = "Đã nạp {0} hóa đơn mua vào, {1} bán ra; bổ sung {4}; {2} hóa đơn đã có từ trước, {3} mục không nhận.";
    public const string Invoice = "Số / Ký hiệu";
    public const string CreateShort = "Tạo mới";
    public const string CommonAccount = "Tài khoản chung";
    public const string ApplyAll = "Áp cho tất cả dòng";
    public const string ApplyTicked = "Áp cho {0} dòng đã chọn";
    public const string TickAll = "Chọn tất cả dòng";
    public const string Batch = "Lập hàng loạt";
    public const string BatchMenu = "Chọn phạm vi lập";
    public const string BatchAll = "Lập tất cả";
    public const string BatchSelected = "Lập hóa đơn đã chọn";
    public const string BatchExplainSelected = "Đã chọn {0} hóa đơn, trong đó {1} hóa đơn đang chờ lập. Chỉ những hóa đơn đã khớp chắc đối tượng và từng dòng mới được lập chứng từ nháp; số còn lại giữ nguyên để duyệt tay.";
    public const string BatchExplain = "Có {0} hóa đơn đang chờ trong danh sách. Chỉ những hóa đơn đã khớp chắc đối tượng và từng dòng mới được lập chứng từ nháp; số còn lại giữ nguyên để duyệt tay.";
    public const string BatchCreatePartners = "Tạo đối tượng mới cho mã số thuế chưa có trong danh mục";
    public const string BatchDone = "Đã lập {1} chứng từ nháp cho {0} hóa đơn; {2} hóa đơn cần duyệt tay.";
    public const string RetailName = "Khách lẻ";
    public const string RetailPartner = "Dùng đối tượng này cho khách không có mã số thuế";
    public const string UnassignedIsService = "Dòng không gắn mặt hàng là dịch vụ (khi TK dùng chung)";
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
    public const string CreatePartner = "Tạo đối tượng mới từ hóa đơn";
    public const string PartnerName = "Tên đối tượng";
    public const string PostingDate = "Ngày hạch toán";
    public const string PeriodMoved = "Kỳ của hóa đơn đã khóa sổ, ngày được chuyển sang kỳ mở.";
    public const string Warehouse = "Kho (dòng hàng hóa)";
    public const string NoWarehouse = "Không qua kho";
    public const string Collapse = "Gộp cả hóa đơn thành một dòng";
    public const string Description = "Diễn giải";
    public const string Account = "Tài khoản";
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
    public const string PickPartner = "Chọn đối tượng, hoặc đánh dấu tạo mới.";
    public const string PickDate = "Nhập ngày hạch toán.";
    public const string PickAccount = "Chọn tài khoản cho mọi dòng.";
    public const string PickItem = "Chọn mặt hàng cho các dòng \"Mặt hàng có sẵn\".";

    public static string PageTitle(EInvoiceDirection direction) =>
        direction == EInvoiceDirection.Sale ? "Hóa đơn bán ra đã nạp" : Title;

    public static string CountText(EInvoiceDirection direction) =>
        direction == EInvoiceDirection.Sale ? "hóa đơn bán ra" : "hóa đơn mua vào";

    public static string Party(EInvoiceDirection direction) => direction == EInvoiceDirection.Sale ? "Người mua" : "Người bán";

    public static string PartnerLabel(EInvoiceDirection direction) => direction == EInvoiceDirection.Sale ? "Khách hàng" : "Nhà cung cấp";

    public static string SearchHint(EInvoiceDirection direction) =>
        direction == EInvoiceDirection.Sale ? "Tìm theo số, ký hiệu, MST, tên người mua" : "Tìm theo số, ký hiệu, MST, tên người bán";

    public static string PartnerHint(EInvoiceMatch match, int candidates) => match switch
    {
        EInvoiceMatch.Remembered => "Theo lần nhập trước.",
        EInvoiceMatch.TaxCode => "Trùng mã số thuế.",
        EInvoiceMatch.SeveralTaxCode => $"Có {candidates} đối tượng trùng mã số thuế, hãy chọn một.",
        EInvoiceMatch.Retail => "Khách không có mã số thuế: dùng đối tượng khách lẻ đã chọn.",
        EInvoiceMatch.SameName => "Đối tượng có tên khách lẻ, hãy xem.",
        EInvoiceMatch.Branch => "Có đối tượng cùng 10 số đầu (chi nhánh hoặc công ty mẹ). Chọn đối tượng đó hoặc tạo mới.",
        _ => "Chưa có đối tượng nào mang mã số thuế này.",
    };

    public static string? MatchBadge(EInvoiceMatch match) => match switch
    {
        EInvoiceMatch.Remembered => "Đã ghi nhớ",
        EInvoiceMatch.SameName => "Trùng tên, hãy xem",
        EInvoiceMatch.SameCode => "Trùng mã hàng",
        EInvoiceMatch.Similar => "Gợi ý theo tên gần giống",
        EInvoiceMatch.PartnerUsual => "Gợi ý TK thường dùng",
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

        if (issues.HasFlag(EInvoiceIssues.Canceled))
        {
            yield return "Hóa đơn đã hủy";
        }

        if (issues.HasFlag(EInvoiceIssues.MissingDetail))
        {
            yield return "Thiếu chi tiết, hãy tải đủ rồi xuất lại";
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

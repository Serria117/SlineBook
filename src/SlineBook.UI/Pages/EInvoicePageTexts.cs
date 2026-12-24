using System.Globalization;
using SlineBook.Application.EInvoices;
using SlineBook.Domain.EInvoices;
using SlineBook.UI.Components;

namespace SlineBook.UI;

/// <summary>Texts of the e-invoice inbox.</summary>
public static class EInvoicePageTexts
{
    public const string Title = "Hóa đơn mua vào";
    public const string Import = "Nạp hóa đơn";
    public const string FetchPortal = "Tải từ cổng thuế";
    public const string FileFilter = "Hóa đơn: XML, ZIP, Excel SlineEtax|*.xml;*.zip;*.xlsx";
    public const string From = "Từ ngày";
    public const string To = "đến ngày";
    public const string ShowIgnored = "Hiện hóa đơn đã bỏ qua";
    public const string StatusFilterAll = "Tất cả";
    public const string StatusFilterPending = "Chờ lập";
    public const string StatusFilterPosted = "Đã hạch toán";
    public const string StatusFilterWarning = "Có lưu ý";
    public const string VoucherColumn = "Chứng từ";
    public const string PendingStatus = "Chờ lập chứng từ";
    public const string PendingCountSubtitle = "{0} chờ lập chứng từ";
    public const string NoTaxCode = "Không có MST";
    public const string PageSummaryTotal = "Tổng cộng ({0} hóa đơn)";
    public const string TotalConverted = "đã quy đổi ngoại tệ";
    public const string TotalWithoutRate = "chưa gồm {0} HĐ thiếu tỷ giá";

    /// <summary>The label of the totals row, which says when it holds converted amounts or leaves invoices out.</summary>
    public static string TotalLabel(int count, EInvoiceTotals totals)
    {
        var parts = new List<string> { string.Format(CultureInfo.InvariantCulture, PageSummaryTotal, SbFormat.Count(count)) };
        if (totals.Converted > 0)
        {
            parts.Add(TotalConverted);
        }

        if (totals.WithoutRate > 0)
        {
            parts.Add(string.Format(CultureInfo.InvariantCulture, TotalWithoutRate, SbFormat.Count(totals.WithoutRate)));
        }

        return string.Join(" · ", parts);
    }

    public const string RowsPerPage = "Số dòng";
    public const string InvoiceCount = "hóa đơn";
    public const string Empty = "Chưa có hóa đơn";
    public const string EmptyDetail = "Bấm \"Tải từ cổng thuế\" để lấy hóa đơn, hoặc \"Nạp hóa đơn\" (XML, ZIP, Excel SlineEtax).";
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
    public const string ConfirmDelete = "Xóa hóa đơn số {0} khỏi danh sách? Có thể nạp lại từ tệp.";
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
    public const string Linked = "Đã lập chứng từ {0}";
    public const string OpenVoucher = "Xem chứng từ";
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
    public const string Handle = "Xử lý";
    public const string CorrectionTitle = "Hóa đơn điều chỉnh, thay thế";
    public const string AdjustmentHeading = "Hóa đơn điều chỉnh {0} số {1}";
    public const string ReplacementHeading = "Hóa đơn thay thế {0} số {1}";
    public const string Adjusts = "Điều chỉnh cho hóa đơn {0} số {1}";
    public const string Replaces = "Thay thế cho hóa đơn {0} số {1}";
    public const string OriginalVoucher = "Chứng từ gốc";
    public const string PickVoucher = "— Chọn chứng từ —";
    public const string VoucherOption = "{0} · {1} · HĐ {2} · {3} · {4}{5}";
    public const string PostedMark = "đã ghi sổ";
    public const string DraftMark = "nháp";
    public const string MatchedMark = " · khớp hóa đơn gốc";
    public const string FilingPeriod = "Kỳ kê khai thuế";
    public const string OriginalPeriodFrom = "Kỳ của hóa đơn gốc (từ {0})";
    public const string CurrentPeriod = "Kỳ của ngày hạch toán";
    public const string OriginalNotFound = "Không tìm thấy chứng từ của hóa đơn gốc. Hãy chọn trong danh sách, hoặc lập chứng từ cho hóa đơn gốc trước.";
    public const string LinkOnlyHint = "Hóa đơn không làm thay đổi số tiền: chỉ gắn vào chứng từ gốc, không hạch toán.";
    public const string SwapHint = "Chứng từ {0} sẽ được thay bằng chứng từ nháp lập từ hóa đơn thay thế.";
    public const string SwapConfirm = "Tôi đồng ý bỏ ghi sổ và xóa chứng từ {0}";
    public const string DifferenceHint = "Chứng từ gốc đã khóa sổ, đã thanh toán hoặc đã gạch nợ nên được giữ nguyên. Chỉ ghi phần chênh lệch dưới đây.";
    public const string Change = "Điều chỉnh";
    public const string Down = "Giảm";
    public const string Up = "Tăng";
    public const string DownTotal = "Giảm: tiền hàng {0}, thuế {1}.";
    public const string UpTotal = "Tăng: tiền hàng {0}, thuế {1}.";
    public const string PostOriginalFirst = "Hãy ghi sổ chứng từ gốc trước khi lập chứng từ giảm trừ.";
    public const string StockReminder = "Tài khoản gốc là hàng tồn kho: hàng đã bán thì chọn 632, đã đưa vào sử dụng thì chọn tài khoản chi phí.";
    public const string StockNotChangedReminder = "Chứng từ gốc có hàng qua kho: chứng từ điều chỉnh này không thay đổi số lượng và giá trị tồn kho. Hãy kiểm tra kho bằng tay.";
    public const string SwapWarehouseReminder = "Chứng từ gốc có hàng qua kho. Khi lập chứng từ mới, hãy kiểm tra đã chọn đúng kho cho dòng hàng hóa.";
    public const string PriorPeriodReminder = "Hàng bán từ năm trước: nếu giảm trừ phát sinh trước khi phát hành báo cáo tài chính năm đó thì ghi vào năm đó. Hãy kiểm tra ngày hạch toán.";
    public const string MakeAsNormal = "Gốc chưa lập chứng từ, lập như hóa đơn thường";
    public const string Continue = "Tiếp tục lập chứng từ";
    public const string LinkedTo = "Đã gắn hóa đơn vào chứng từ {0}.";
    public const string AccountMissing = "Hãy chọn tài khoản cho mọi dòng.";
    public const string Deductible = "Được khấu trừ";
    public const string VatSummaryTitle = "Tổng hợp thuế";
    public const string TaxAmount = "Tiền thuế";
    public const string GoodsAmount = "Tiền hàng";
    public const string SummaryTotal = "Cộng";
    public const string CreateDrafts = "Tạo chứng từ nháp";
    public const string Created = "Đã tạo chứng từ nháp {0}.";
    public const string PickPartner = "Chọn đối tượng, hoặc đánh dấu tạo mới.";
    public const string PickDate = "Nhập ngày hạch toán.";
    public const string PickAccount = "Chọn tài khoản cho mọi dòng.";
    public const string PickItem = "Chọn mặt hàng cho các dòng \"Mặt hàng có sẵn\".";

    public static string PageTitle(EInvoiceDirection direction) =>
        direction == EInvoiceDirection.Sale ? "Hóa đơn bán ra" : Title;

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
            yield return "Thiếu chi tiết, hãy tải đủ rồi nạp lại";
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

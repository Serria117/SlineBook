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

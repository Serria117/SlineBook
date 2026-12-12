using SlineBook.Application.Portal;

namespace SlineBook.UI;

/// <summary>Texts of the "fetch from the tax portal" dialog (ADR-062).</summary>
public static class PortalFetchTexts
{
    public const string Title = "Tải hóa đơn từ cổng thuế";
    public const string FromLabel = "Từ ngày";
    public const string ToLabel = "Đến ngày";
    public const string Groups = "Nhóm hóa đơn";
    public const string DownloadXml = "Tải cả tệp XML gốc khi cổng thuế có";
    public const string DownloadXmlHint = "Tắt để tải nhanh hơn: hóa đơn chỉ có chi tiết JSON, không có tệp gốc để đối chiếu.";
    public const string GroupsHint = "Nhóm 5 và 6 chỉ có ở danh sách mua vào. Tách riêng máy tính tiền để khi luồng đó bị quá tải vẫn chạy được các luồng khác.";
    public const string Direction = "Chiều hóa đơn";
    public const string Purchase = "Mua vào";
    public const string Sale = "Bán ra";
    public const string Account = "Tài khoản cổng hóa đơn";
    public const string Password = "Mật khẩu";
    public const string Remember = "Nhớ mật khẩu trên máy này (chỉ người dùng Windows hiện tại đọc được)";

    public const string ThisMonth = "Tháng này";
    public const string LastMonth = "Tháng trước";
    public const string ThisQuarter = "Quý này";

    public const string Estimate = "Sẽ đăng nhập và tra {0} danh sách; mỗi danh sách (và mỗi trang khi phân trang) cần một mã xác nhận riêng, rồi tải chi tiết từng hóa đơn.";
    public const string EstimateBreakdown = "Mua vào {0} danh sách · Bán ra {1} danh sách";
    public const string EstimateTime = "Mỗi yêu cầu cách nhau ít nhất 1 giây, nên thời gian tuỳ số hóa đơn.";
    public const string RateNote = "Cổng thuế giới hạn truy cập. Nếu mã xác nhận tự động sai 3 lần, hộp thoại sẽ hiện ảnh để bạn gõ tay; sai mật khẩu thì dừng ngay, không thử lại.";
    public const string Start = "Bắt đầu tải";
    public const string Cancel = "Hủy";
    public const string CancelRun = "Hủy lượt tải";
    public const string Close = "Đóng";

    public const string StageSignIn = "Đăng nhập cổng thuế";
    public const string StageListing = "Tra cứu danh sách";
    public const string StageDownloading = "Tải chi tiết và XML gốc";
    public const string StageImporting = "Nhập vào hộp thư";
    public const string Queried = "Đã tra";
    public const string Details = "Chi tiết";
    public const string Xml = "XML gốc";
    public const string Failed = "Lỗi";

    public const string ListingStep = "Tra danh sách";
    public const string DownloadingTitle = "Tải chi tiết và XML gốc";
    public const string Found = "hóa đơn";
    public const string Downloading = "Đang tải";
    public const string Seen = "Đã thấy";
    public const string FailuresTitle = "{0} hóa đơn chưa tải được";
    public const string FailuresStep = "Bước";
    public const string FailuresReason = "Lý do";
    public const string Retry = "Thử lại {0} hóa đơn";
    public const string RetryHint = "Thử lại chỉ tải lại những hóa đơn này, không tra lại danh sách và không tốn thêm mã xác nhận.";
    public const string NoFailures = "Không có hóa đơn lỗi.";
    public const string ResultTitle = "Kết quả";
    public const string Invoices = "hóa đơn đã tra";
    public const string Imported = "đã nhập hộp thư";
    public const string WithXml = "có XML gốc";
    public const string WithoutXml = "không có XML gốc";
    public const string Duplicates = "Đã có từ trước";
    public const string Updated = "Cập nhật";
    public const string Rejected = "Từ chối";
    public const string RejectedTitle = "Hóa đơn không nhập được";
    public const string MoreRejected = "và {0} dòng khác";
    public const string Copy = "Sao chép danh sách";
    public const string NoXmlHint = "Hóa đơn không có XML gốc vẫn vào hộp thư với đầy đủ dòng hàng lấy từ chi tiết. Nếu cần bản gốc, xuất bảng kê Excel của SlineEtax cho kỳ này rồi dùng \"Nạp hóa đơn\".";
    public const string Saved = "Đã ghi lượt tải vào lịch sử.";

    public const string PendingCount = "Có {0} hóa đơn chờ tải lại. Chỉ tải chi tiết và XML của những hóa đơn này, không tra lại danh sách.";
    public const string CaptchaTitle = "Nhập mã xác nhận";
    public const string CaptchaRejected = "Mã tự động bị cổng thuế từ chối 3 lần. Gõ các ký tự trong ảnh:";
    public const string CaptchaNotRecognised = "Không đọc được mã tự động 3 lần. Gõ các ký tự trong ảnh:";
    public const string CaptchaSend = "Gửi mã";
    public const string CaptchaHint = "Chữ thường và chữ số. Ảnh do cổng trả về, không lưu lại.";

    public static string Group(PortalListGroups groups) => groups switch
    {
        PortalListGroups.Standard => "Hóa đơn thường (5 + 6), không máy tính tiền",
        PortalListGroups.Coded => "Chỉ nhóm 5 — đã cấp mã",
        PortalListGroups.CodeLess => "Chỉ nhóm 6 — đã nhận không mã",
        PortalListGroups.CashRegister => "Chỉ máy tính tiền (sco-query)",
        _ => "Tất cả — nhóm 5, nhóm 6 và máy tính tiền",
    };
}

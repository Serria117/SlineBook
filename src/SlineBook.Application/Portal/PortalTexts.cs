namespace SlineBook.Application.Portal;

/// <summary>
/// Vietnamese messages of the e-invoice portal feature, in one place (global rule 2).
/// </summary>
public static class PortalTexts
{
    public const string CaptchaEmpty = "Cổng thuế không trả về mã xác nhận. Hãy thử lại.";
    public const string CaptchaUnrecognized = "Không đọc được mã xác nhận của cổng thuế. Hãy thử lại.";
    public const string CaptchaUnavailable = "Không tải được mã xác nhận của cổng thuế. Kiểm tra kết nối rồi thử lại.";
    public const string CaptchaCancelled = "Đã bỏ qua bước nhập mã xác nhận.";
    public const string TooManyCaptchaAttempts = "Cổng thuế từ chối mã xác nhận quá nhiều lần. Hãy thử lại sau.";

    public const string LoginFailed = "Tên đăng nhập hoặc mật khẩu cổng thuế không đúng.";
    public const string AccountLocked = "Tài khoản cổng thuế đã bị khóa. Liên hệ cơ quan thuế để mở lại.";
    public const string SessionExpired = "Phiên đăng nhập cổng thuế đã hết hạn. Đăng nhập lại.";

    public const string CredentialsMissing = "Chưa có mật khẩu cổng hóa đơn của đơn vị. Mở hộp thoại tải và nhập tài khoản một lần.";
    public const string DatesReversed = "Ngày bắt đầu phải trước ngày kết thúc.";
    public const string NoDirection = "Chọn ít nhất một chiều hóa đơn.";
    public const string NoListSelected = "Lựa chọn này không có danh sách nào trên cổng thuế. Chọn lại nhóm hoặc chiều hóa đơn.";
    public const string Cancelled = "Đã hủy lượt tải.";

    public const string PortalUnreachable = "Không kết nối được cổng thuế. Kiểm tra mạng rồi thử lại.";
    public const string QueryFailed = "Không tra cứu được danh sách hóa đơn trên cổng thuế.";
    public const string DetailFailed = "Không lấy được chi tiết hóa đơn từ cổng thuế.";
    public const string NoInvoiceAccess = "Cổng thuế không cho xem hóa đơn này.";
    public const string ExportFailed = "Không lấy được tệp XML hóa đơn từ cổng thuế.";
    public const string NoOriginalXml = "Cổng thuế không có tệp XML gốc của hóa đơn này.";
    public const string PortalBusy = "Cổng thuế đang giới hạn truy cập. Hãy thử lại sau ít phút.";
}

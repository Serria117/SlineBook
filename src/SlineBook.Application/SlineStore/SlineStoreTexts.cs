namespace SlineBook.Application.SlineStore;

/// <summary>Messages of the connection to the SLINE invoice store, shown to the user (ADR-076).</summary>
public static class SlineStoreTexts
{
    public const string InvalidKey = "API key không đúng, đã hết hạn hoặc đã bị thu hồi. Liên hệ admin SLINE để lấy key mới.";

    public const string TooManyRequests = "Gửi yêu cầu quá nhanh. Thử lại sau một phút.";

    public const string Unreachable = "Không kết nối được kho hóa đơn. Dữ liệu đã nạp vẫn được giữ.";

    public const string WrongAddress = "Địa chỉ SLINE không đúng: máy chủ không trả lời như kho hóa đơn.";

    public const string InvalidUrl =
        "Địa chỉ SLINE phải bắt đầu bằng https:// (http:// chỉ dùng cho localhost), không kèm tài khoản, tham số hay dấu #.";

    public const string KeyRequired = "Nhập API key của máy chủ này.";

    public const string KeyFormat = "API key phải bắt đầu bằng slb_ và không có khoảng trắng.";

    public const string NotConfigured = "Chưa khai báo kết nối SLINE.";

    public const string CursorStuck = "Kho hóa đơn trả dữ liệu không tiến thêm, đã dừng đồng bộ.";

    public const string Cancelled = "Đã dừng đồng bộ. Các trang đã nạp vẫn được giữ.";

    public const string SaveFailed = "Không lưu được dữ liệu vào bộ dữ liệu. Các trang đã nạp trước đó vẫn được giữ.";

    public static string Forbidden(string taxCode) =>
        taxCode.Length == 0 ? "API key không được cấp quyền." : $"API key không được cấp quyền cho MST {taxCode}.";

    public static string BadRequest(string errorCode) =>
        errorCode.Length == 0 ? "Kho hóa đơn từ chối yêu cầu." : $"Kho hóa đơn từ chối yêu cầu (mã lỗi {errorCode}).";

    public static string ServerError(int status) => $"Kho hóa đơn báo lỗi (HTTP {status}).";

    public static string ExpiresSoon(int days) =>
        days <= 0 ? "API key sắp hết hạn trong hôm nay." : $"API key còn {days} ngày là hết hạn.";

    public static string CoverageFailed(string reason) => $"Không kiểm tra được số ngày chưa tải: {reason}";
}

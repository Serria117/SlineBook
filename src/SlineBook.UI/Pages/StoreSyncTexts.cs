using System.Globalization;
using SlineBook.UI.Components;

namespace SlineBook.UI;

/// <summary>Texts of the SLINE connection and "sync from the SLINE invoice store" dialogs (ADR-076).</summary>
public static class StoreSyncTexts
{
    public const string Button = "Đồng bộ từ kho SLINE";
    public const string SyncTitle = "Đồng bộ từ kho SLINE";
    public const string ConnectionTitle = "Kết nối SLINE";
    public const string DeletedOnStore = "Đã xóa trên kho";

    public const string ServerUrl = "Địa chỉ SLINE";
    public const string ServerUrlHint = "Bắt đầu bằng https://";
    public const string ApiKey = "API key";
    public const string KeySaved = "Đã lưu API key. Để trống để giữ key đang lưu.";
    public const string KeyNew = "Admin SLINE cấp key, bắt đầu bằng slb_. Key không hiện lại sau khi lưu.";
    public const string Test = "Kiểm tra kết nối";
    public const string Testing = "Đang kiểm tra…";
    public const string Remove = "Xóa kết nối";
    public const string ConfirmRemove = "Xóa địa chỉ SLINE và API key đã lưu trên máy này? Hóa đơn đã nạp vẫn được giữ.";
    public const string StoreSource = "Kho SLINE";

    public const string FileFailed = "Không ghi được tệp lưu kết nối trên máy này.";
    public const string Saved = "Đã lưu kết nối SLINE.";
    public const string Removed = "Đã xóa kết nối SLINE.";

    public const string Connected = "Kết nối được.";
    public const string KeyName = "Tên key";
    public const string Expiry = "Hết hạn {0} (còn {1} ngày)";
    public const string Allowed = "API key được cấp quyền cho đơn vị đang mở (MST {0}).";
    public const string NotAllowed = "API key KHÔNG được cấp quyền cho đơn vị đang mở (MST {0}). Liên hệ admin SLINE.";
    public const string NoCompanyTaxCode = "Đơn vị đang mở chưa có mã số thuế nên không đồng bộ được.";
    public const string AllowedTaxCodes = "Key đang được cấp cho MST: {0}";

    public const string NotConfigured = "Chưa khai báo kết nối SLINE trên máy này.";
    public const string Setup = "Khai báo kết nối";
    public const string Settings = "Cài đặt kết nối";
    public const string Server = "Máy chủ";
    public const string LastSynced = "Đồng bộ lần cuối: {0}";
    public const string NeverSynced = "Đồng bộ lần cuối: chưa đồng bộ";
    public const string LastError = "Lỗi lần trước: {0}";
    public const string FromStart = "Đồng bộ lại từ đầu";
    public const string FromStartHint = "Đọc lại toàn bộ kho từ ngày bắt đầu hạch toán. Hóa đơn đã có không bị nạp trùng.";
    public const string NoVouchers = "Đồng bộ chỉ đưa hóa đơn vào hộp thư, không lập chứng từ.";
    public const string Start = "Đồng bộ";
    public const string Again = "Đồng bộ tiếp";
    public const string Stop = "Dừng";

    public const string Running = "Đang đồng bộ…";
    public const string Progress = "Đã nạp {0} trang, {1} hóa đơn.";
    public const string CheckingCoverage = "Đang kiểm tra các ngày kho chưa tải…";

    public const string Done = "Đồng bộ xong.";
    public const string DoneWithWarning = "Đã nạp xong, nhưng cần lưu ý: {0}";
    public const string Failed = "Đồng bộ dừng: {0}";
    public const string PartialCounts = "Số liệu dưới đây chỉ gồm các trang đã nạp được.";
    public const string AddedPurchases = "Mua vào thêm mới";
    public const string AddedSales = "Bán ra thêm mới";
    public const string Updated = "Cập nhật";
    public const string Duplicates = "Đã có sẵn";
    public const string SkippedBeforeStart = "Bỏ qua (trước ngày hạch toán)";
    public const string MissingDetail = "Thiếu chi tiết";
    public const string Deleted = "Bị xóa trên kho";

    public const string RejectedTitle = "Bị từ chối ({0})";
    public const string BadKeysTitle = "Khóa hóa đơn không đọc được ({0})";
    public const string MissingDaysTitle = "Ngày kho chưa tải từ cổng thuế";
    public const string MissingDaysHint = "Kho có thể còn thiếu hóa đơn của những ngày này.";
    public const string MissingPurchaseDays = "Mua vào ({0} ngày)";
    public const string MissingSaleDays = "Bán ra ({0} ngày)";
    public const string FailedDetails = "Kho tải lỗi chi tiết của {0} hóa đơn.";
    public const string MoreRows = "… và {0} dòng nữa.";

    public static string LastSyncedText(DateTimeOffset? at) =>
        at is { } value ? string.Format(CultureInfo.InvariantCulture, LastSynced, SbFormat.DateTime(value)) : NeverSynced;

    public static string ExpiryText(DateTimeOffset expiresAt, int daysLeft) => string.Format(
        CultureInfo.InvariantCulture, Expiry,
        SbFormat.Date(DateOnly.FromDateTime(expiresAt.ToLocalTime().DateTime)), Math.Max(0, daysLeft));

    /// <summary>Consecutive days joined into ranges, in date order: "01/05/2026 – 03/05/2026", "07/05/2026".</summary>
    public static IReadOnlyList<string> DayRanges(IEnumerable<DateOnly> days)
    {
        var ranges = new List<(DateOnly From, DateOnly To)>();
        foreach (var day in days.Distinct().Order())
        {
            if (ranges.Count > 0 && ranges[^1].To.AddDays(1) == day)
            {
                ranges[^1] = (ranges[^1].From, day);
            }
            else
            {
                ranges.Add((day, day));
            }
        }

        return ranges
            .Select(r => r.From == r.To ? SbFormat.Date(r.From) : $"{SbFormat.Date(r.From)} – {SbFormat.Date(r.To)}")
            .ToList();
    }
}

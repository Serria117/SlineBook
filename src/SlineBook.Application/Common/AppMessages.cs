namespace SlineBook.Application.Common;

/// <summary>
/// Vietnamese messages produced by the Application layer (validation and business errors), kept in one place.
/// Labels and texts of the screens live in <c>SlineBook.UI.UiText</c> and the Desktop's <c>UiText</c>.
/// </summary>
public static class AppMessages
{
    public const string Forbidden = "Bạn không có quyền thực hiện thao tác này.";
    public const string NotSignedIn = "Bạn chưa đăng nhập.";

    public const string LoginFailed = "Tên đăng nhập hoặc mật khẩu không đúng.";
    public const string UserInactive = "Tài khoản đã bị khóa.";
    public const string UserNameRequired = "Nhập tên đăng nhập.";
    public const string PasswordTooShort = "Mật khẩu phải có ít nhất 8 ký tự.";
    public const string PasswordMismatch = "Mật khẩu nhập lại không khớp.";
    public const string AdminAlreadyExists = "Hệ thống đã có tài khoản quản trị.";

    public const string AliasRequired = "Nhập tên dữ liệu.";
    public const string AliasTooLong = "Tên dữ liệu tối đa 100 ký tự.";
    public const string AliasTaken = "Tên dữ liệu đã được dùng. Chọn tên khác.";
    public const string CompanyNameRequired = "Nhập tên doanh nghiệp.";
    public const string CompanyRequired = "Chọn doanh nghiệp.";
    public const string CompanyTaxCodeTaken = "Đã có doanh nghiệp dùng mã số thuế này.";
    public const string CompanyNotFound = "Không tìm thấy doanh nghiệp.";
    public const string TaxCodeInvalid = "Mã số thuế phải có 10 số, 12 số hoặc dạng 0123456789-001.";
    public const string RegimeRequired = "Chọn chế độ kế toán.";
    public const string RegimeUnknown = "Chế độ kế toán không có trong danh sách.";
    public const string FiscalMonthInvalid = "Tháng bắt đầu năm tài chính phải từ 1 đến 12.";
    public const string SectorRequired = "Chọn ít nhất một lĩnh vực hoạt động.";
    public const string PeriodicInventoryNotAllowedTt99 = "Theo danh mục tài khoản TT99 (TK 611, 631 bãi bỏ), chưa hỗ trợ phương pháp kiểm kê định kỳ cho TT99.";
    public const string DecimalsInvalid = "Số chữ số thập phân từ 0 đến 6.";
    public const string PolicyValueInvalid = "Giá trị thiết lập không hợp lệ.";
    public const string NoDatasetOpen = "Chưa mở dữ liệu làm việc.";
    public const string AccountNotFound = "Không tìm thấy tài khoản.";
    public const string AccountNumberTaken = "Số hiệu tài khoản đã tồn tại.";
    public const string AccountHasActiveChildren = "Tài khoản còn tài khoản chi tiết đang sử dụng.";
    public const string ConcurrencyConflict = "Dữ liệu vừa được người khác sửa. Hãy tải lại rồi thử lại.";
    public const string PolicyAlreadyEffective = "Đã có thiết lập với ngày hiệu lực này.";
    public const string VatRateNotFound = "Không tìm thấy nhóm tỷ lệ GTGT.";
    public const string VatRateCodeTaken = "Đã có nhóm cùng mã và ngày hiệu lực.";
    public const string DatasetNotFound = "Không tìm thấy dữ liệu.";
    public const string DatasetNotReady = "Dữ liệu chưa sẵn sàng để mở.";

    public const string NoCreateDbPermission =
        "Tài khoản PostgreSQL đang dùng không có quyền CREATEDB nên không tạo được cơ sở dữ liệu. " +
        "Hãy dùng tài khoản khác hoặc nhờ quản trị cấp quyền: ALTER ROLE <tên> CREATEDB;";

    public const string HostRequired = "Nhập địa chỉ máy chủ.";
    public const string PortInvalid = "Cổng phải từ 1 đến 65535.";
    public const string DbUserRequired = "Nhập tài khoản PostgreSQL.";
    public const string ProfileNameRequired = "Nhập tên hồ sơ kết nối.";

    public const string CatalogItemNotFound = "Không tìm thấy bản ghi danh mục.";
    public const string WarehouseInUse = "Kho đã có chứng từ hoặc tồn đầu kỳ, không xóa được. Bỏ chọn \"Đang sử dụng\" để ngừng dùng.";
    public const string CatalogItemCodeTaken = "Mã đã tồn tại trong danh mục này.";
    public const string CatalogCodeRequired = "Nhập mã.";
    public const string CatalogNameRequired = "Nhập tên.";

    public const string TaxLookupNotConfigured = "Chưa cấu hình Casso App ID / App Secret trong appsettings.local.json hoặc biến môi trường SLINEBOOK_CASSO_APP_ID, SLINEBOOK_CASSO_APP_SECRET.";
    public const string TaxLookupNotFound = "Không tìm thấy thông tin doanh nghiệp với mã số thuế này.";
    public const string TaxLookupAuthFailed = "Xác thực dịch vụ tra cứu MST thất bại. Kiểm tra lại App ID / App Secret và quyền idkit:business:read.";
    public const string TaxLookupRateLimited = "Đã vượt giới hạn lượt tra cứu MST. Vui lòng thử lại sau.";
    public const string TaxLookupNetworkError = "Không kết nối được dịch vụ tra cứu MST. Kiểm tra kết nối mạng và thử lại.";

    public const string BackupFileNotFound = "Không tìm thấy tệp sao lưu.";
    public const string BackupFileInvalid = "Tệp sao lưu không hợp lệ hoặc bị hỏng.";
    public const string BackupChecksumMismatch = "Tệp sao lưu không khớp mã kiểm tra toàn vẹn (SHA-256).";
    public const string PostgresToolsNotFound = "Không tìm thấy công cụ PostgreSQL ({0}). Vui lòng cài đặt PostgreSQL hoặc pgAdmin 4 trên máy này.";
    public const string BackupDestinationRequired = "Chọn đường dẫn lưu tệp sao lưu.";
    public const string BackupDatasetNotReady = "Chỉ có thể sao lưu dữ liệu ở trạng thái sẵn sàng.";
    public const string BackupFailed = "Sao lưu dữ liệu thất bại: {0}";
    public const string RestoreFailed = "Phục hồi dữ liệu thất bại: {0}";
    public const string RestoreTargetDatasetNotFound = "Không tìm thấy dữ liệu đích cần ghi đè trong doanh nghiệp đang chọn.";
    public const string DeleteDatasetFailed = "Xóa dữ liệu thất bại: {0}";
    public const string BackupTaxCodeMatch = "Khớp mã số thuế doanh nghiệp ({0}). Có thể phục hồi dữ liệu này.";
    public const string BackupTaxCodeMismatch = "Tệp sao lưu thuộc doanh nghiệp \"{0}\" (MST: {1}), không khớp với doanh nghiệp đang chọn \"{2}\" (MST: {3}). Không thể phục hồi.";
    public const string BackupHasTaxCodeTargetNone = "Tệp sao lưu thuộc doanh nghiệp \"{0}\" (MST: {1}), trong khi doanh nghiệp đang chọn \"{2}\" chưa khai báo mã số thuế. Không thể phục hồi.";
    public const string BackupNoTaxCodeTargetHas = "Tệp sao lưu thuộc doanh nghiệp \"{0}\" (chưa có MST), không khớp với doanh nghiệp đang chọn \"{1}\" (MST: {2}). Không thể phục hồi.";
    public const string BackupNoTaxCodeSameCompany = "Cả hai đều chưa khai báo MST nhưng cùng thuộc một đơn vị gốc. Có thể phục hồi.";
    public const string BackupNoTaxCodeDifferentCompany = "Doanh nghiệp trong tệp sao lưu và doanh nghiệp đang chọn đều chưa có mã số thuế và không cùng đơn vị gốc, nên không thể xác minh quyền sở hữu để phục hồi.";
}

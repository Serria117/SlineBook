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
    public const string DatasetNotFound = "Không tìm thấy dữ liệu.";
    public const string DatasetNotReady = "Dữ liệu chưa sẵn sàng để mở.";

    public const string NoCreateDbPermission =
        "Tài khoản PostgreSQL đang dùng không có quyền CREATEDB nên không tạo được cơ sở dữ liệu. " +
        "Hãy dùng tài khoản khác hoặc nhờ quản trị cấp quyền: ALTER ROLE <tên> CREATEDB;";

    public const string HostRequired = "Nhập địa chỉ máy chủ.";
    public const string PortInvalid = "Cổng phải từ 1 đến 65535.";
    public const string DbUserRequired = "Nhập tài khoản PostgreSQL.";
    public const string ProfileNameRequired = "Nhập tên hồ sơ kết nối.";
}

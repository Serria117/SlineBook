namespace SlineBook.Desktop;

/// <summary>Vietnamese texts of the WPF windows, kept in one place for easy editing.</summary>
public static class UiText
{
    public const string AppName = "SLINE Kế toán";
    public const string LoginTitle = "Đăng nhập";
    public const string Version = "Phiên bản 0.1";
    public const string ServerLabel = "Máy chủ dữ liệu";
    public const string NoConnection = "Chưa cấu hình kết nối";
    public const string Change = "Đổi";
    public const string UserName = "Tên đăng nhập";
    public const string Password = "Mật khẩu";
    public const string Login = "Đăng nhập";
    public const string SignOut = "Đăng xuất";
    public const string Hello = "Xin chào,";
    public const string Connecting = "Đang kết nối…";
    public const string Testing = "Đang kiểm tra kết nối…";
    public const string CannotConnect = "Không kết nối được máy chủ dữ liệu:";

    public const string Company = "Đơn vị làm việc";
    public const string AddCompany = "Thêm doanh nghiệp";
    public const string Dataset = "Dữ liệu";
    public const string AddDataset = "Thêm dữ liệu";
    public const string OpenDataset = "Vào làm việc";
    public const string NoCompanyAdmin = "Chưa có doanh nghiệp. Bấm \"Thêm doanh nghiệp\" để bắt đầu.";
    public const string NoCompanyUser = "Bạn chưa được cấp quyền vào đơn vị nào.";
    public const string NoDatasetAdmin = "Đơn vị này chưa có dữ liệu. Bấm \"Thêm dữ liệu\".";
    public const string NoDatasetUser = "Bạn chưa được cấp quyền vào dữ liệu nào của đơn vị này.";

    public const string ConnectionTitle = "Kết nối máy chủ dữ liệu";
    public const string KindLocal = "Máy này";
    public const string KindServer = "Máy chủ";
    public const string KindVpn = "Qua VPN";
    public const string Host = "Máy chủ (tên miền hoặc IP)";
    public const string Port = "Cổng";
    public const string DbUser = "Tài khoản PostgreSQL";
    public const string DbPassword = "Mật khẩu PostgreSQL";
    public const string SavePassword = "Lưu mật khẩu (mã hóa DPAPI)";
    public const string RequireSsl = "Bắt buộc SSL";
    public const string TestConnection = "Kiểm tra";
    public const string Save = "Lưu";

    public const string MasterMissingTitle = "Khởi tạo cơ sở dữ liệu";
    public const string MasterMissing = "Máy chủ chưa có cơ sở dữ liệu sline_master. Tạo mới ngay bây giờ?";
    public const string MasterUpgradeTitle = "Nâng cấp cơ sở dữ liệu";
    public const string MasterUpgrade = "Cơ sở dữ liệu sline_master cần nâng cấp ({0} bước). Nên sao lưu trước khi nâng cấp. Tiếp tục?";
    public const string DatasetUpgrade = "Dữ liệu \"{0}\" cần nâng cấp ({1} bước) để dùng với phiên bản này. Nên sao lưu trước khi nâng cấp. Tiếp tục?";

    public const string FirstAdminTitle = "Tạo tài khoản quản trị";
    public const string FirstAdminIntro = "Đây là lần đầu dùng máy chủ này. Tạo tài khoản quản trị hệ thống để đăng nhập.";
    public const string DisplayName = "Tên hiển thị";
    public const string ConfirmPassword = "Nhập lại mật khẩu";
    public const string Create = "Tạo";
    public const string Cancel = "Hủy";

    public const string CreateDatasetTitle = "Thêm dữ liệu";
    public const string CreateCompanyTitle = "Thêm doanh nghiệp";
    public const string CompanyName = "Tên doanh nghiệp";
    public const string TaxCode = "Mã số thuế (không bắt buộc)";
    public const string Address = "Địa chỉ";
    public const string Alias = "Tên dữ liệu (không sửa được sau khi tạo)";
    public const string Regime = "Chế độ kế toán";
    public const string StartDate = "Ngày bắt đầu hạch toán";
    public const string FiscalMonth = "Tháng bắt đầu năm tài chính";
    public const string SuggestedAccounts = "Mở sẵn các tài khoản chi tiết gợi ý (TT99)";
    public const string Creating = "Đang tạo cơ sở dữ liệu…";
    public const string DbNameHint = "Tên cơ sở dữ liệu do hệ thống tự đặt theo mã số thuế của doanh nghiệp.";

    public const string ErrorTitle = "Lỗi";
    public const string ConfirmTitle = "Xác nhận";
}

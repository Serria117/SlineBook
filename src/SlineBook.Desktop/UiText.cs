namespace SlineBook.Desktop;

/// <summary>Vietnamese texts of the WPF windows, kept in one place for easy editing.</summary>
public static class UiText
{
    public const string AppName = "SLINE Kế toán";
    public const string StartTitle = "Kết nối và chọn dữ liệu";
    public const string Tagline = "Một ứng dụng, nhiều doanh nghiệp, đúng chế độ kế toán";
    public const string TaglineDetail = "Mỗi bộ dữ liệu có cơ sở dữ liệu riêng. Cấu hình, danh mục chung và chế độ kế toán TT133 · TT200 · TT99 được quản lý tập trung.";
    public const string MasterDbHint = "— người dùng, phân quyền, danh sách doanh nghiệp và bộ dữ liệu, mẫu chế độ kế toán";
    public const string DatasetDbHint = "— chứng từ, sổ sách, số dư của từng bộ dữ liệu";
    public const string Footer = "Kết nối PostgreSQL trên máy này, máy chủ LAN hoặc qua VPN";

    public const string Step1 = "Bước 1";
    public const string Step1Title = "Kết nối máy chủ dữ liệu và đăng nhập";
    public const string KindLocal = "Máy này";
    public const string KindLocalHint = "localhost";
    public const string KindServer = "Máy chủ";
    public const string KindServerHint = "LAN / tên miền / IP";
    public const string KindVpn = "Qua VPN";
    public const string KindVpnHint = "Tailscale / WireGuard";
    public const string Host = "Máy chủ (tên miền hoặc IP)";
    public const string Port = "Cổng";
    public const string DbUser = "Tài khoản PostgreSQL";
    public const string DbPassword = "Mật khẩu PostgreSQL";
    public const string SaveProfile = "Lưu hồ sơ kết nối (mã hóa DPAPI)";
    public const string RequireSsl = "Bắt buộc SSL";
    public const string TestConnection = "Kiểm tra kết nối";
    public const string AppUser = "Tên đăng nhập SlineBook";
    public const string AppPassword = "Mật khẩu SlineBook";
    public const string Login = "Đăng nhập";
    public const string Testing = "Đang kiểm tra kết nối…";
    public const string Connecting = "Đang kết nối…";

    public const string Step2 = "Bước 2";
    public const string Step2Title = "Chọn dữ liệu làm việc";
    public const string CreateDataset = "+ Tạo dữ liệu mới";
    public const string OpenDataset = "Mở dữ liệu →";
    public const string ColDataset = "Dữ liệu";
    public const string ColRegime = "Chế độ";
    public const string ColStart = "Bắt đầu hạch toán";
    public const string ColUpdated = "Cập nhật";
    public const string NotSignedInYet = "Đăng nhập để xem danh sách dữ liệu.";
    public const string NoDatasets = "Chưa có dữ liệu nào. Bấm \"Tạo dữ liệu mới\" để bắt đầu.";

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

    public const string CreateDatasetTitle = "Tạo dữ liệu mới";
    public const string CompanyExisting = "Doanh nghiệp có sẵn";
    public const string CompanyNew = "Doanh nghiệp mới";
    public const string CompanyName = "Tên doanh nghiệp";
    public const string TaxCode = "Mã số thuế (không bắt buộc)";
    public const string Address = "Địa chỉ";
    public const string Alias = "Tên dữ liệu (không sửa được sau khi tạo)";
    public const string Regime = "Chế độ kế toán";
    public const string StartDate = "Ngày bắt đầu hạch toán";
    public const string FiscalMonth = "Tháng bắt đầu năm tài chính";
    public const string SuggestedAccounts = "Mở sẵn các tài khoản chi tiết gợi ý (TT99)";
    public const string Creating = "Đang tạo cơ sở dữ liệu…";
    public const string DbNameHint = "Tên cơ sở dữ liệu do hệ thống tự đặt theo mã số thuế.";

    public const string ErrorTitle = "Lỗi";
    public const string ConfirmTitle = "Xác nhận";
}

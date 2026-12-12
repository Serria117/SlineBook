namespace SlineBook.Application.Banking.Statements;

public static class StatementTexts
{
    public const string Unreadable = "Không đọc được tệp. Chỉ nhận sao kê Excel (.xlsx) không đặt mật khẩu.";
    public const string UnknownLayout = "Chưa nhận ra mẫu sao kê này. Ghép cột để thêm mẫu.";
    public const string NoLines = "Không đọc được giao dịch nào trong tệp.";
    public const string BadAmount = "Dòng {0}: không đọc được số tiền \"{1}\".";
    public const string BalanceBreak = "Dòng {0}: số dư không khớp với dòng trước.";
    public const string OpeningMismatch = "Số dư đầu kỳ không khớp với giao dịch đầu tiên.";
    public const string ClosingMismatch = "Số dư cuối kỳ không khớp với các giao dịch.";
    public const string NotVnd = "Chỉ nhập được sao kê tiền VND (tệp ghi {0}).";
    public const string AccountUnknown = "Tài khoản số {0} chưa có trong danh mục tài khoản ngân hàng của đơn vị đang mở.";
    public const string AccountRequired = "Tệp không ghi số tài khoản. Chọn tài khoản ngân hàng.";
    public const string AccountDiffers = "Tệp là của tài khoản số {0}, không phải tài khoản đã chọn.";
    public const string AllDuplicates = "Mọi giao dịch trong tệp đã được nhập trước đó.";
    public const string Changed = "Giao dịch vừa được nhập ở nơi khác. Tải lại rồi thử lại.";
    public const string NotFound = "Không tìm thấy sao kê.";
    public const string LayoutNameRequired = "Đặt tên cho mẫu (tối đa 80 ký tự).";
    public const string LayoutColumnsRequired = "Cần chọn cột Ngày, cột Nội dung và ít nhất một cột Ghi nợ hoặc Ghi có.";
    public const string TaxCodeDiffers = "Mã số thuế trên sao kê ({0}) khác mã số thuế đơn vị đang mở.";
    public const string NotChecked = "Tệp không có số dư nên không kiểm tra được số tiền đã đọc.";
}

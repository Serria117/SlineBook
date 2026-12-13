using SlineBook.Application.Banking.Statements;

namespace SlineBook.UI.Pages;

public static class BankStatementPageTexts
{
    public const string Title = "Sao kê ngân hàng";
    public const string Count = "{0} sao kê đã nhập";
    public const string Import = "Nhập sao kê";
    public const string Delete = "Xóa sao kê";
    public const string Layouts = "Mẫu tự ghép";
    public const string FileFilter = "Sao kê Excel (*.xlsx)|*.xlsx";
    public const string Empty = "Chưa nhập sao kê nào";
    public const string EmptyDetail = "Tải file Excel sao kê từ internet banking rồi bấm Nhập sao kê.";
    public const string Account = "Tài khoản";
    public const string Period = "Kỳ sao kê";
    public const string Lines = "Số giao dịch";
    public const string Opening = "Số dư đầu kỳ";
    public const string Closing = "Số dư cuối kỳ";
    public const string File = "Tệp";
    public const string ImportedAt = "Ngày nhập";
    public const string Search = "Tìm theo nội dung, đối tác, số bút toán";
    public const string Date = "Ngày";
    public const string Reference = "Số bút toán";
    public const string MoneyIn = "Tiền vào";
    public const string MoneyOut = "Tiền ra";
    public const string Charges = "Phí + VAT";
    public const string Balance = "Số dư";
    public const string Partner = "Đối tác";
    public const string Description = "Nội dung";
    public const string Totals = "{0} giao dịch · Vào {1} · Ra {2}";
    public const string NoMatch = "Không có giao dịch nào khớp từ khóa.";
    public const string ConfirmDelete = "Xóa sao kê kỳ {0} của tài khoản {1} cùng {2} giao dịch?";
    public const string Deleted = "Đã xóa sao kê.";

    public const string ImportTitle = "Nhập sao kê";
    public const string Reading = "Đang đọc tệp…";
    public const string Layout = "Mẫu";
    public const string AccountNumber = "Số tài khoản";
    public const string FileCounts = "{0} giao dịch, trong đó {1} đã nhập trước đó";
    public const string FileTotals = "Vào {0} · Ra {1}";
    public const string ChooseAccount = "Chọn tài khoản ngân hàng";
    public const string MapColumns = "Ghép cột";
    public const string AddAccount = "Thêm tài khoản ngân hàng";
    public const string AddAccountDenied = "Bạn chưa có quyền thêm tài khoản ngân hàng.";
    public const string Ready = "Sẵn sàng nhập";
    public const string Blocked = "Chưa nhập được";
    public const string Imported = "Đã nhập";
    public const string DoImport = "Nhập {0} tệp";
    public const string Close = "Đóng";
    public const string Result = "Đã nhập {0} giao dịch, bỏ qua {1} giao dịch đã có.";

    public const string MapTitle = "Ghép cột · {0}";
    public const string MapHint = "Chọn dòng tiêu đề, rồi cho biết mỗi thông tin nằm ở cột nào. Mẫu lưu lại dùng chung cho mọi đơn vị.";
    public const string HeaderRow = "Dòng tiêu đề";
    public const string RowNumber = "Dòng {0}";
    public const string LayoutName = "Tên mẫu";
    public const string LayoutNameHint = "Ví dụ tên ngân hàng. Trùng tên thì thay mẫu cũ.";
    public const string NotUsed = "(không có)";
    public const string Sample = "Đầu tệp";
    public const string SaveLayout = "Lưu mẫu";
    public const string LayoutSaved = "Đã lưu mẫu.";
    public const string LayoutsEmpty = "Chưa có mẫu nào tự ghép. Vietcombank, MB, Techcombank đã cài sẵn.";
    public const string LayoutDeleted = "Đã xóa mẫu.";
    public const string AdminOnly = "Chỉ quản trị hệ thống thêm được mẫu mới.";

    public static string FieldName(StatementField field) => field switch
    {
        StatementField.TransactionTime => "Ngày giao dịch *",
        StatementField.PostingDate => "Ngày hạch toán",
        StatementField.Reference => "Số bút toán",
        StatementField.Debit => "Ghi nợ (tiền ra) *",
        StatementField.Credit => "Ghi có (tiền vào) *",
        StatementField.Fee => "Phí / lãi",
        StatementField.FeeVat => "VAT của phí",
        StatementField.Balance => "Số dư",
        StatementField.CounterBank => "Ngân hàng đối ứng",
        StatementField.CounterAccount => "Tài khoản đối ứng",
        StatementField.CounterName => "Tên đối ứng",
        StatementField.Description => "Nội dung *",
        _ => field.ToString(),
    };
}

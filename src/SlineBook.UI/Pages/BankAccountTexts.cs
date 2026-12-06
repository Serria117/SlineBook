namespace SlineBook.UI;

/// <summary>Texts of the own bank account catalog (mockup docs/mockups/BankAccounts.html).</summary>
public static class BankAccountPageTexts
{
    public const string Add = "+ Thêm tài khoản ngân hàng";
    public const string Search = "Tìm theo mã, ngân hàng, số tài khoản, TK kế toán…";
    public const string Empty = "Chưa có tài khoản ngân hàng";
    public const string EmptyDetail = "Thêm tài khoản ngân hàng của đơn vị và gắn với tài khoản kế toán dưới 112.";
    public const string NoMatch = "Không có tài khoản ngân hàng phù hợp.";
    public const string NewTitle = "Thêm tài khoản ngân hàng";
    public const string EditTitle = "Sửa tài khoản ngân hàng {0}";
    public const string Bank = "Ngân hàng";
    public const string AccountNumber = "Số tài khoản";
    public const string Holder = "Chủ tài khoản";
    public const string Branch = "Chi nhánh / phòng giao dịch";
    public const string GlAccount = "Tài khoản kế toán";
    public const string GlSection = "Tài khoản kế toán gắn với tài khoản ngân hàng";
    public const string ModePick = "Chọn TK kế toán có sẵn";
    public const string ModePickHint = "TK lá dưới 112 chưa gắn tài khoản ngân hàng nào";
    public const string ModeNew = "Tự tạo TK con mới";
    public const string ModeNewHint = "Tạo TK con dưới TK cha và gắn luôn";
    public const string ParentAccount = "TK cha";
    public const string GlPlaceholder = "Gõ số hoặc tên TK, ví dụ 11213…";
    public const string ParentPlaceholder = "Chọn TK cha dưới 112…";
    public const string Preview = "Sẽ tạo: {0} – {1}";
    public const string NewAccountNote = "TK con mới kế thừa tính chất của TK cha; số TK = số TK cha + 2 chữ số thứ tự. Chỉ tạo được dưới TK cha chưa có phát sinh hoặc số dư đầu kỳ.";
    public const string PickGl = "Chọn tài khoản kế toán.";
    public const string PickParent = "Chọn TK cha.";
    public const string PickBank = "Chọn ngân hàng.";
    public const string NeedNumber = "Nhập số tài khoản.";
    public const string Saved = "Đã lưu tài khoản ngân hàng {0}";
    public const string Tracking = "Đã đưa vào sử dụng";
    public const string Stopped = "Đã ngừng sử dụng";
    public const string Count = "{0} tài khoản ngân hàng";
}

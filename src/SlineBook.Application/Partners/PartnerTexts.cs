using SlineBook.Domain.Partners;

namespace SlineBook.Application.Partners;

/// <summary>Vietnamese texts of the partner catalog (messages, labels shared by UI and Excel).</summary>
public static class PartnerTexts
{
    public const string NotFound = "Không tìm thấy đối tượng.";
    public const string GroupNotFound = "Không tìm thấy nhóm.";
    public const string CodeTaken = "Mã {0} đã được dùng. Mã gợi ý: {1}.";
    public const string CodeTakenRetry = "Mã đối tượng vừa được người khác dùng. Hãy lưu lại để lấy mã mới.";
    public const string CodeLocked = "Đã có {0} chứng từ: không đổi được mã, chỉ được ngừng theo dõi.";
    public const string CannotDelete = "Đã có {0} chứng từ: không xóa được, chỉ được ngừng theo dõi.";
    public const string TaxCodeFormat = "Mã số thuế phải gồm 10 số, 10 số kèm 3 số chi nhánh (0123456789-001) hoặc 12 số.";
    public const string TaxCodeChecksum = "Mã số thuế sai số kiểm tra.";
    public const string TaxCodeDuplicate = "Mã số thuế {0} đã có ở: {1}. Vẫn lưu?";
    public const string AccountInvalid = "Tài khoản {0} không có hoặc đang ngừng sử dụng trong hệ thống tài khoản.";
    public const string EmployeeInvalid = "Nhân viên phụ trách phải là đối tượng có vai trò nhân viên.";
    public const string GroupCodeTaken = "Mã nhóm đã tồn tại.";
    public const string GroupHasMembers = "Nhóm còn {0} đối tượng; hãy chuyển họ sang nhóm khác trước khi xóa.";
    public const string GroupHasChildren = "Nhóm còn nhóm con; hãy xóa hoặc chuyển nhóm con trước.";
    public const string GroupInactive = "Nhóm {0} đang ngừng sử dụng.";
    public const string MergeSame = "Hãy chọn hai đối tượng khác nhau để gộp.";
    public const string FilterNameTaken = "Đã có bộ lọc tên này.";
    public const string SequenceNotFound = "Không tìm thấy cấu hình mã tự sinh.";

    public const string Customer = "Khách hàng";
    public const string Supplier = "Nhà cung cấp";
    public const string Employee = "Nhân viên";
    public const string Organization = "Tổ chức";
    public const string Individual = "Cá nhân";

    public static string Role(PartnerRoleType role) => role switch
    {
        PartnerRoleType.Customer => Customer,
        PartnerRoleType.Supplier => Supplier,
        _ => Employee,
    };

    public static string Kind(PartnerKind kind) => kind == PartnerKind.Individual ? Individual : Organization;

    public static string Sequence(string entityType) => entityType switch
    {
        CodeSequence.Customer => Customer,
        CodeSequence.Supplier => Supplier,
        CodeSequence.Employee => Employee,
        _ => entityType,
    };
}

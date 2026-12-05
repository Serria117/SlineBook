using SlineBook.Domain.Common;
using SlineBook.Domain.TaxCodes;

namespace SlineBook.Domain.Partners;

/// <summary>Customer, supplier or employee ("đối tượng"). One row per partner; roles are in <see cref="Roles"/>.</summary>
public sealed class Partner : AuditableEntity
{
    public const int CodeMaxLength = 30;
    public const int NameMaxLength = 400;

    private readonly List<PartnerRole> _roles = [];
    private readonly List<PartnerContact> _contacts = [];
    private readonly List<PartnerBankAccount> _bankAccounts = [];
    private readonly List<PartnerDeliveryAddress> _deliveryAddresses = [];

    private Partner()
    {
    }

    public string Code { get; private set; } = string.Empty;

    /// <summary>Upper-case copy of <see cref="Code"/> with a unique index: codes are unique ignoring case.</summary>
    public string CodeNormalized { get; private set; } = string.Empty;

    public PartnerKind Kind { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string? ShortName { get; private set; }

    public string? TaxCode { get; private set; }

    /// <summary>Mã đơn vị quan hệ ngân sách, when the partner has one.</summary>
    public string? BudgetUnitCode { get; private set; }

    public string? Address { get; private set; }

    public string? ProvinceCode { get; private set; }

    public string? WardCode { get; private set; }

    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    public string? InvoiceEmail { get; private set; }

    public string? Website { get; private set; }

    public string? Note { get; private set; }

    public bool IsActive { get; private set; } = true;

    /// <summary>Code, names, tax code and phone without diacritics, for accent-insensitive search.</summary>
    public string SearchText { get; private set; } = string.Empty;

    public IReadOnlyList<PartnerRole> Roles => _roles;

    public IReadOnlyList<PartnerContact> Contacts => _contacts;

    public IReadOnlyList<PartnerBankAccount> BankAccounts => _bankAccounts;

    public IReadOnlyList<PartnerDeliveryAddress> DeliveryAddresses => _deliveryAddresses;

    public static string Normalize(string code) => code.Trim().ToUpperInvariant();

    public static Partner Create(string code, PartnerKind kind, PartnerInfo info)
    {
        var partner = new Partner();
        partner.ChangeCode(code);
        partner.Update(kind, info);
        return partner;
    }

    public bool HasRole(PartnerRoleType role) => _roles.Any(r => r.Role == role);

    public PartnerRole? RoleOf(PartnerRoleType role) => _roles.FirstOrDefault(r => r.Role == role);

    /// <summary>Changes the code. The caller checks first that no voucher references the partner (brief §7.3).</summary>
    public void ChangeCode(string code)
    {
        var value = PartnerRules.Required(code, CodeMaxLength, "partner.code_required", "Chưa nhập mã đối tượng");
        if (value.Any(char.IsWhiteSpace))
        {
            throw new DomainException("partner.code_invalid", "Mã đối tượng không được chứa khoảng trắng.");
        }

        Code = value;
        CodeNormalized = Normalize(value);
        RefreshSearchText();
    }

    public void Update(PartnerKind kind, PartnerInfo info)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new DomainException("partner.kind_invalid", "Loại đối tượng không hợp lệ.");
        }

        string? taxCode = null;
        if (!string.IsNullOrWhiteSpace(info.TaxCode))
        {
            taxCode = TaxCodes.TaxCode.TryParse(info.TaxCode, out var parsed)
                ? parsed!.Value
                : throw new DomainException("partner.tax_code_format", "Mã số thuế phải gồm 10 số, 10 số kèm 3 số chi nhánh (0123456789-001) hoặc 12 số.");
        }

        Kind = kind;
        Name = PartnerRules.Required(info.Name, NameMaxLength, "partner.name_required", "Chưa nhập tên đối tượng");
        ShortName = PartnerRules.Optional(info.ShortName, 100, "Tên viết tắt");
        TaxCode = taxCode;
        BudgetUnitCode = PartnerRules.Optional(info.BudgetUnitCode, 20, "Mã ĐVQHNS");
        Address = PartnerRules.Optional(info.Address, 500, "Địa chỉ");
        ProvinceCode = PartnerRules.Optional(info.ProvinceCode, 20, "Tỉnh/Thành phố");
        WardCode = PartnerRules.Optional(info.WardCode, 20, "Phường/Xã");
        Phone = PartnerRules.Optional(info.Phone, 50, "Điện thoại");
        Email = PartnerRules.Email(info.Email, "Email");
        InvoiceEmail = PartnerRules.Email(info.InvoiceEmail, "Email nhận hóa đơn");
        Website = PartnerRules.Optional(info.Website, 200, "Website");
        Note = PartnerRules.Optional(info.Note, 2000, "Ghi chú");
        RefreshSearchText();
    }

    private void RefreshSearchText() =>
        SearchText = Common.SearchText.Normalize(string.Join(' ', new[] { Code, Name, ShortName, TaxCode, Phone }.Where(v => !string.IsNullOrEmpty(v))));

    /// <summary>
    /// Sets the roles. Existing role rows are kept (same id) and updated; roles not listed are removed.
    /// <paramref name="groups"/> holds the groups referenced by the settings, to check their role type.
    /// </summary>
    public void SetRoles(IReadOnlyCollection<PartnerRoleSettings> settings, IReadOnlyDictionary<Guid, PartnerGroup> groups)
    {
        if (settings.Count == 0)
        {
            throw new DomainException("partner.role_required", "Chọn ít nhất một vai trò: khách hàng, nhà cung cấp hoặc nhân viên.");
        }

        if (settings.GroupBy(s => s.Role).Any(g => g.Count() > 1))
        {
            throw new DomainException("partner.role_duplicate", "Mỗi vai trò chỉ khai báo một lần.");
        }

        foreach (var s in settings)
        {
            if (s.EmployeeInChargeId == Id)
            {
                throw new DomainException("partner.employee_self", "Nhân viên phụ trách không được là chính đối tượng này.");
            }

            if (s.GroupId is { } groupId)
            {
                if (!groups.TryGetValue(groupId, out var group) || group.RoleType != s.Role)
                {
                    throw new DomainException("partner.group_role_mismatch", "Nhóm đã chọn không thuộc vai trò này.");
                }
            }
        }

        _roles.RemoveAll(r => settings.All(s => s.Role != r.Role));
        foreach (var s in settings)
        {
            var role = RoleOf(s.Role);
            if (role is null)
            {
                role = new PartnerRole(Id, s.Role);
                _roles.Add(role);
            }

            role.Apply(s);
        }
    }

    public void ReplaceContacts(IEnumerable<PartnerContact> contacts)
    {
        _contacts.Clear();
        _contacts.AddRange(contacts);
    }

    public void ReplaceBankAccounts(IEnumerable<PartnerBankAccount> accounts)
    {
        _bankAccounts.Clear();
        _bankAccounts.AddRange(accounts);
        KeepOneDefault(_bankAccounts, a => a.IsDefault, a => a.IsDefault = false);
    }

    public void ReplaceDeliveryAddresses(IEnumerable<PartnerDeliveryAddress> addresses)
    {
        _deliveryAddresses.Clear();
        _deliveryAddresses.AddRange(addresses);
        KeepOneDefault(_deliveryAddresses, a => a.IsDefault, a => a.IsDefault = false);
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;

    /// <summary>Moves the partner into another group of the same role (or out of any group).</summary>
    public void MoveToGroup(PartnerRoleType role, PartnerGroup? group)
    {
        var current = RoleOf(role) ?? throw new DomainException("partner.role_missing", "Đối tượng không có vai trò này.");
        if (group is not null && group.RoleType != role)
        {
            throw new DomainException("partner.group_role_mismatch", "Nhóm đã chọn không thuộc vai trò này.");
        }

        current.GroupId = group?.Id;
    }

    private static void KeepOneDefault<T>(List<T> items, Func<T, bool> isDefault, Action<T> clear)
    {
        foreach (var extra in items.Where(isDefault).Skip(1).ToList())
        {
            clear(extra);
        }
    }
}

/// <summary>General information of a partner, as entered on the form.</summary>
public sealed record PartnerInfo(
    string Name,
    string? ShortName = null,
    string? TaxCode = null,
    string? BudgetUnitCode = null,
    string? Address = null,
    string? ProvinceCode = null,
    string? WardCode = null,
    string? Phone = null,
    string? Email = null,
    string? InvoiceEmail = null,
    string? Website = null,
    string? Note = null);

/// <summary>Settings of one role. Null values inherit the group default (brief §7.2).</summary>
public sealed record PartnerRoleSettings(
    PartnerRoleType Role,
    Guid? GroupId = null,
    string? AccountCode = null,
    int? PaymentTermDays = null,
    decimal? CreditLimit = null,
    Guid? EmployeeInChargeId = null);

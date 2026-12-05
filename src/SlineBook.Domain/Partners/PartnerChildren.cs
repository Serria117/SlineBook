using SlineBook.Domain.Common;

namespace SlineBook.Domain.Partners;

/// <summary>A role of a partner. <c>null</c> account, term and limit inherit the group defaults.</summary>
public sealed class PartnerRole : Entity
{
    private PartnerRole()
    {
    }

    internal PartnerRole(Guid partnerId, PartnerRoleType role)
    {
        PartnerId = partnerId;
        Role = role;
    }

    public Guid PartnerId { get; private set; }

    public PartnerRoleType Role { get; private set; }

    public Guid? GroupId { get; internal set; }

    public string? AccountCode { get; internal set; }

    public int? PaymentTermDays { get; internal set; }

    public decimal? CreditLimit { get; internal set; }

    public Guid? EmployeeInChargeId { get; private set; }

    internal void Apply(PartnerRoleSettings s)
    {
        GroupId = s.Role == PartnerRoleType.Employee ? null : s.GroupId;
        AccountCode = string.IsNullOrWhiteSpace(s.AccountCode) ? null : s.AccountCode.Trim();
        PaymentTermDays = PartnerRules.Days(s.PaymentTermDays);
        CreditLimit = PartnerRules.Money(s.CreditLimit);
        EmployeeInChargeId = s.EmployeeInChargeId;
    }
}

public sealed class PartnerContact : Entity
{
    private PartnerContact()
    {
    }

    public PartnerContact(string fullName, string? position = null, string? phone = null, string? email = null, bool receivesInvoice = false)
    {
        FullName = PartnerRules.Required(fullName, 200, "partner.contact_name_required", "Chưa nhập họ tên người liên hệ");
        Position = PartnerRules.Optional(position, 100, "Chức vụ");
        Phone = PartnerRules.Optional(phone, 50, "Điện thoại người liên hệ");
        Email = PartnerRules.Email(email, "Email người liên hệ");
        ReceivesInvoice = receivesInvoice;
    }

    public Guid PartnerId { get; private set; }

    public string FullName { get; private set; } = string.Empty;

    public string? Position { get; private set; }

    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    public bool ReceivesInvoice { get; private set; }
}

public sealed class PartnerBankAccount : Entity
{
    private PartnerBankAccount()
    {
    }

    public PartnerBankAccount(string accountNumber, string? bankCode, string? bankName, string? branch = null, string? accountHolder = null, bool isDefault = false)
    {
        var number = PartnerRules.Required(accountNumber, 50, "partner.bank_account_required", "Chưa nhập số tài khoản ngân hàng");
        AccountNumber = number.Replace(" ", string.Empty, StringComparison.Ordinal);
        BankCode = PartnerRules.Optional(bankCode, 20, "Mã ngân hàng");
        BankName = PartnerRules.Optional(bankName, 300, "Tên ngân hàng");
        if (BankCode is null && BankName is null)
        {
            throw new DomainException("partner.bank_required", $"Chưa chọn ngân hàng cho tài khoản {AccountNumber}.");
        }

        Branch = PartnerRules.Optional(branch, 200, "Chi nhánh");
        AccountHolder = PartnerRules.Optional(accountHolder, 200, "Chủ tài khoản");
        IsDefault = isDefault;
    }

    public Guid PartnerId { get; private set; }

    public string AccountNumber { get; private set; } = string.Empty;

    /// <summary>Code in the master bank catalog (<c>bank.code</c>), when the catalog is loaded.</summary>
    public string? BankCode { get; private set; }

    /// <summary>Bank name as entered or copied from the catalog.</summary>
    public string? BankName { get; private set; }

    public string? Branch { get; private set; }

    public string? AccountHolder { get; private set; }

    public bool IsDefault { get; internal set; }
}

public sealed class PartnerDeliveryAddress : Entity
{
    private PartnerDeliveryAddress()
    {
    }

    public PartnerDeliveryAddress(string address, string? provinceCode = null, string? wardCode = null, string? recipient = null, string? phone = null, bool isDefault = false)
    {
        Address = PartnerRules.Required(address, 500, "partner.delivery_address_required", "Chưa nhập địa chỉ giao hàng");
        ProvinceCode = PartnerRules.Optional(provinceCode, 20, "Tỉnh/Thành phố");
        WardCode = PartnerRules.Optional(wardCode, 20, "Phường/Xã");
        Recipient = PartnerRules.Optional(recipient, 200, "Người nhận");
        Phone = PartnerRules.Optional(phone, 50, "Điện thoại người nhận");
        IsDefault = isDefault;
    }

    public Guid PartnerId { get; private set; }

    public string Address { get; private set; } = string.Empty;

    public string? ProvinceCode { get; private set; }

    public string? WardCode { get; private set; }

    public string? Recipient { get; private set; }

    public string? Phone { get; private set; }

    public bool IsDefault { get; internal set; }
}

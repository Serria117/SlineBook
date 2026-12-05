using SlineBook.Domain.Partners;

namespace SlineBook.Application.Partners;

public enum PartnerStatusFilter
{
    Active = 1,
    Inactive = 2,
    All = 3,
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount);

/// <summary>Filter of a customer/supplier/employee list. <see cref="GroupId"/> includes its subgroups.</summary>
public sealed record PartnerFilter(
    PartnerRoleType Role,
    Guid? GroupId = null,
    bool Ungrouped = false,
    string? Search = null,
    PartnerStatusFilter Status = PartnerStatusFilter.Active,
    bool MissingTaxCode = false);

public sealed record PartnerListItemDto(
    Guid Id,
    string Code,
    string Name,
    PartnerKind Kind,
    string? TaxCode,
    Guid? GroupId,
    string? GroupName,
    string? Phone,
    int? PaymentTermDays,
    bool TermInherited,
    bool IsActive);

public sealed record PartnerContactDto(string FullName, string? Position = null, string? Phone = null, string? Email = null, bool ReceivesInvoice = false);

public sealed record PartnerBankAccountDto(string AccountNumber, string? BankCode, string? BankName, string? Branch = null, string? AccountHolder = null, bool IsDefault = false);

public sealed record PartnerDeliveryAddressDto(string Address, string? ProvinceCode = null, string? WardCode = null, string? Recipient = null, string? Phone = null, bool IsDefault = false);

public sealed record PartnerRoleDto(
    PartnerRoleType Role,
    Guid? GroupId,
    string? GroupName,
    string? AccountCode,
    int? PaymentTermDays,
    decimal? CreditLimit,
    Guid? EmployeeInChargeId,
    string? EmployeeInChargeName,
    GroupDefaults? GroupDefaults,
    EffectiveRoleSettings Effective);

public sealed record PartnerDetailDto(
    Guid Id,
    string Code,
    PartnerKind Kind,
    PartnerInfo Info,
    bool IsActive,
    IReadOnlyList<PartnerRoleDto> Roles,
    IReadOnlyList<PartnerContactDto> Contacts,
    IReadOnlyList<PartnerBankAccountDto> BankAccounts,
    IReadOnlyList<PartnerDeliveryAddressDto> DeliveryAddresses,
    int UsageCount,
    DateTimeOffset CreatedAt,
    string? CreatedBy,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy,
    uint RowVersion);

public sealed record PartnerGroupDto(
    Guid Id,
    PartnerRoleType RoleType,
    string Code,
    string Name,
    Guid? ParentId,
    int Level,
    string? DefaultAccountCode,
    int? DefaultPaymentTermDays,
    decimal? DefaultCreditLimit,
    bool IsActive,
    int MemberCount,
    uint RowVersion);

public sealed record PartnerGroupTree(IReadOnlyList<PartnerGroupDto> Groups, int UngroupedCount, int TotalCount);

public sealed record LookupItem(string Code, string Name);

public sealed record PartnerLookups(
    IReadOnlyList<PartnerGroupDto> CustomerGroups,
    IReadOnlyList<PartnerGroupDto> SupplierGroups,
    IReadOnlyList<LookupItem> Accounts,
    IReadOnlyList<PartnerOption> Employees,
    IReadOnlyList<LookupItem> Provinces,
    IReadOnlyList<LookupItem> Banks,
    bool TaxLookupAvailable);

public sealed record PartnerOption(Guid Id, string Code, string Name);

public sealed record SavedPartner(Guid Id, string Code, uint RowVersion);

public sealed record SavedFilterDto(Guid Id, string Name, string Json);

public sealed record CodeSequenceDto(string EntityType, string Title, string Prefix, int Padding, long NextNumber, string Example);

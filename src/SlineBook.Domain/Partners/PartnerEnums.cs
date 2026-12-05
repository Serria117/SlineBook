namespace SlineBook.Domain.Partners;

public enum PartnerKind
{
    Organization = 1,
    Individual = 2,
}

/// <summary>Roles of a partner (brief §7.1): one partner table, the customer and supplier lists are filtered views.</summary>
public enum PartnerRoleType
{
    Customer = 1,
    Supplier = 2,
    Employee = 3,
}

/// <summary>How a change of a group's default values is applied (brief §7.3).</summary>
public enum GroupDefaultsApplyMode
{
    /// <summary>Partners that inherit the changed value keep the old value (it is copied onto them first).</summary>
    NewPartnersOnly = 1,

    /// <summary>Only the group changes; every partner that inherits the value follows it.</summary>
    AllInheriting = 2,
}

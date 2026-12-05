using SlineBook.Domain.Common;

namespace SlineBook.Domain.Partners;

/// <summary>Customer or supplier group, at most <see cref="MaxLevel"/> levels, with defaults for its partners.</summary>
public sealed class PartnerGroup : AuditableEntity
{
    public const int MaxLevel = 3;
    public const int CodeMaxLength = 20;

    private PartnerGroup()
    {
    }

    public PartnerRoleType RoleType { get; private set; }

    public string Code { get; private set; } = string.Empty;

    /// <summary>Upper-case code; unique per role type.</summary>
    public string CodeNormalized { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public Guid? ParentId { get; private set; }

    public int Level { get; private set; } = 1;

    public string? DefaultAccountCode { get; private set; }

    public int? DefaultPaymentTermDays { get; private set; }

    public decimal? DefaultCreditLimit { get; private set; }

    public bool IsActive { get; private set; } = true;

    public GroupDefaults Defaults => new(DefaultAccountCode, DefaultPaymentTermDays, DefaultCreditLimit);

    public static PartnerGroup Create(PartnerRoleType roleType, string code, string name, PartnerGroup? parent, GroupDefaults defaults)
    {
        if (roleType is not (PartnerRoleType.Customer or PartnerRoleType.Supplier))
        {
            throw new DomainException("group.role_invalid", "Nhóm chỉ dùng cho khách hàng hoặc nhà cung cấp.");
        }

        var group = new PartnerGroup { RoleType = roleType };
        group.Rename(code, name);
        group.SetParent(parent);
        group.SetDefaults(defaults);
        return group;
    }

    public void Rename(string code, string name)
    {
        Code = PartnerRules.Required(code, CodeMaxLength, "group.code_required", "Chưa nhập mã nhóm");
        if (Code.Any(char.IsWhiteSpace))
        {
            throw new DomainException("group.code_invalid", "Mã nhóm không được chứa khoảng trắng.");
        }

        CodeNormalized = Code.ToUpperInvariant();
        Name = PartnerRules.Required(name, 200, "group.name_required", "Chưa nhập tên nhóm");
    }

    /// <summary>
    /// Sets the parent group. The caller passes the depth of this group's own subtree (0 when it has no children)
    /// so that moving a group with children cannot exceed <see cref="MaxLevel"/>.
    /// </summary>
    public void SetParent(PartnerGroup? parent, int subtreeDepth = 0)
    {
        if (parent is null)
        {
            ParentId = null;
            Level = 1;
            return;
        }

        if (parent.Id == Id)
        {
            throw new DomainException("group.parent_self", "Nhóm không thể thuộc chính nó.");
        }

        if (parent.RoleType != RoleType)
        {
            throw new DomainException("group.parent_role", "Nhóm cha phải cùng loại (khách hàng hoặc nhà cung cấp).");
        }

        if (parent.Level + 1 + subtreeDepth > MaxLevel)
        {
            throw new DomainException("group.too_deep", $"Nhóm chỉ được tối đa {MaxLevel} cấp.");
        }

        ParentId = parent.Id;
        Level = parent.Level + 1;
    }

    public void SetDefaults(GroupDefaults defaults)
    {
        DefaultAccountCode = string.IsNullOrWhiteSpace(defaults.AccountCode) ? null : defaults.AccountCode.Trim();
        DefaultPaymentTermDays = PartnerRules.Days(defaults.PaymentTermDays);
        DefaultCreditLimit = PartnerRules.Money(defaults.CreditLimit);
    }

    /// <summary>
    /// Changes the defaults (brief §7.3). With <see cref="GroupDefaultsApplyMode.NewPartnersOnly"/> the old value is
    /// first copied onto every member that inherits a changed value, so existing partners keep what they had.
    /// </summary>
    public void ChangeDefaults(GroupDefaults defaults, GroupDefaultsApplyMode mode, IEnumerable<PartnerRole> members)
    {
        var old = Defaults;
        SetDefaults(defaults);
        var current = Defaults;
        if (mode != GroupDefaultsApplyMode.NewPartnersOnly)
        {
            return;
        }

        foreach (var role in members.Where(m => m.GroupId == Id))
        {
            if (old.AccountCode != current.AccountCode && role.AccountCode is null)
            {
                role.AccountCode = old.AccountCode;
            }

            if (old.PaymentTermDays != current.PaymentTermDays && role.PaymentTermDays is null)
            {
                role.PaymentTermDays = old.PaymentTermDays;
            }

            if (old.CreditLimit != current.CreditLimit && role.CreditLimit is null)
            {
                role.CreditLimit = old.CreditLimit;
            }
        }
    }

    /// <summary>Members affected by a change: those in the group, and those that set every changed value themselves.</summary>
    public static (int Members, int Overridden) CountAffected(GroupDefaults old, GroupDefaults changed, IEnumerable<PartnerRole> members)
    {
        var total = 0;
        var overridden = 0;
        foreach (var role in members)
        {
            total++;
            var inheritsAny =
                (old.AccountCode != changed.AccountCode && role.AccountCode is null)
                || (old.PaymentTermDays != changed.PaymentTermDays && role.PaymentTermDays is null)
                || (old.CreditLimit != changed.CreditLimit && role.CreditLimit is null);
            if (!inheritsAny)
            {
                overridden++;
            }
        }

        return (total, overridden);
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}

public sealed record GroupDefaults(string? AccountCode = null, int? PaymentTermDays = null, decimal? CreditLimit = null);

/// <summary>Values of a role in force: the partner's own value, else the group default, else the system default.</summary>
public sealed record EffectiveRoleSettings(
    string? AccountCode,
    bool AccountInherited,
    int? PaymentTermDays,
    bool TermInherited,
    decimal? CreditLimit,
    bool LimitInherited)
{
    /// <summary>
    /// System default receivable/payable account when neither the partner nor its group sets one.
    /// DECISION NEEDED: default account of the employee role (141 tạm ứng or 334 phải trả người lao động); none for now.
    /// </summary>
    public static string? SystemDefaultAccount(PartnerRoleType role) => role switch
    {
        PartnerRoleType.Customer => "131",
        PartnerRoleType.Supplier => "331",
        _ => null,
    };

    public static EffectiveRoleSettings Of(PartnerRole role, PartnerGroup? group) =>
        Of(role.Role, role.AccountCode, role.PaymentTermDays, role.CreditLimit, group?.Defaults);

    public static EffectiveRoleSettings Of(PartnerRoleType roleType, string? account, int? term, decimal? limit, GroupDefaults? group) =>
        new(
            account ?? group?.AccountCode ?? SystemDefaultAccount(roleType),
            account is null,
            term ?? group?.PaymentTermDays,
            term is null,
            limit ?? group?.CreditLimit,
            limit is null);
}

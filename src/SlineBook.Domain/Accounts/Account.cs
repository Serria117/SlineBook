using System.Text.RegularExpressions;
using SlineBook.Domain.Common;

namespace SlineBook.Domain.Accounts;

/// <summary>Balance nature of an account ("tính chất số dư"), from the regime package.</summary>
public enum BalanceNature
{
    /// <summary>Dư Nợ.</summary>
    Debit = 1,

    /// <summary>Dư Có.</summary>
    Credit = 2,

    /// <summary>Lưỡng tính: may have a debit or a credit balance (receivables, payables, taxes…).</summary>
    Both = 3,

    /// <summary>Không có số dư cuối kỳ: closed to 911/154 at period end (classes 5–9).</summary>
    None = 4,
}

/// <summary>Account group of the regime workbook.</summary>
public enum AccountCategory
{
    /// <summary>Tài sản (loại 1, 2).</summary>
    Asset = 1,

    /// <summary>Nợ phải trả (loại 3).</summary>
    Liability = 2,

    /// <summary>Vốn chủ sở hữu (loại 4).</summary>
    Equity = 3,

    /// <summary>Doanh thu, chi phí, thu nhập và xác định KQKD (loại 5–9).</summary>
    IncomeStatement = 4,
}

/// <summary>Where an account of a dataset comes from.</summary>
public enum AccountOrigin
{
    /// <summary>Defined by the regime package.</summary>
    Regime = 1,

    /// <summary>"(Doanh nghiệp tự chi tiết)" row of TT99, created only when the user opted in (D10).</summary>
    Suggested = 2,

    /// <summary>Detail account added by the user.</summary>
    User = 3,
}

/// <summary>
/// An account of the chart of accounts of one dataset. Numbers are digits only; a child's number starts with
/// its parent's number and is longer (e.g. 1111 under 111). Regime accounts can be deactivated but not deleted.
/// </summary>
public sealed partial class Account : AuditableEntity
{
    public const int NumberMaxLength = 20;
    public const int NameMaxLength = 255;

    private Account()
    {
    }

    private Account(string number, string name, int level, Guid? parentId, BalanceNature nature, AccountCategory category, AccountOrigin origin)
    {
        Number = number;
        Name = name;
        Level = level;
        ParentId = parentId;
        BalanceNature = nature;
        Category = category;
        Origin = origin;
        IsActive = true;
    }

    public string Number { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>1 for three-digit accounts, parent level + 1 below.</summary>
    public int Level { get; private set; }

    public Guid? ParentId { get; private set; }

    public BalanceNature BalanceNature { get; private set; }

    public AccountCategory Category { get; private set; }

    public AccountOrigin Origin { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>Creates an account defined by the regime package (or a suggested TT99 detail row).</summary>
    public static Account FromRegime(string number, string name, int level, Account? parent, BalanceNature nature, AccountCategory category, AccountOrigin origin)
    {
        if (origin == AccountOrigin.User)
        {
            throw new ArgumentException("Use CreateDetail for user accounts.", nameof(origin));
        }

        EnsureNumber(number);
        EnsureName(name);
        if (parent is not null && !IsValidChildNumber(parent.Number, number))
        {
            throw new DomainException("account.number_parent", $"Số hiệu {number} không bắt đầu bằng số hiệu tài khoản cha {parent.Number}.");
        }

        return new Account(number, name.Trim(), level, parent?.Id, nature, category, origin);
    }

    /// <summary>Adds a detail account of the business under <paramref name="parent"/> ("tài khoản chi tiết").</summary>
    public static Account CreateDetail(Account parent, string number, string name, BalanceNature? nature = null)
    {
        ArgumentNullException.ThrowIfNull(parent);
        number = (number ?? string.Empty).Trim();
        EnsureNumber(number);
        EnsureName(name);
        if (!IsValidChildNumber(parent.Number, number))
        {
            throw new DomainException("account.number_parent", $"Số hiệu tài khoản chi tiết phải bắt đầu bằng {parent.Number} và dài hơn.");
        }

        if (!parent.IsActive)
        {
            throw new DomainException("account.parent_inactive", "Không thể thêm tài khoản chi tiết dưới tài khoản đã ngừng sử dụng.");
        }

        return new Account(number, name.Trim(), parent.Level + 1, parent.Id, nature ?? parent.BalanceNature, parent.Category, AccountOrigin.User);
    }

    public void Rename(string name)
    {
        if (Origin != AccountOrigin.User)
        {
            throw new DomainException("account.regime_readonly", "Tên tài khoản theo chế độ kế toán không được sửa.");
        }

        EnsureName(name);
        Name = name.Trim();
    }

    /// <summary>Updates the name of a regime account during a package upgrade.</summary>
    public void ApplyRegimeName(string name)
    {
        EnsureName(name);
        Name = name.Trim();
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;

    public static bool IsValidNumber(string? number) =>
        number is not null && number.Length is >= 3 and <= NumberMaxLength && DigitsOnly().IsMatch(number);

    public static bool IsValidChildNumber(string parentNumber, string childNumber) =>
        IsValidNumber(childNumber) && childNumber.Length > parentNumber.Length && childNumber.StartsWith(parentNumber, StringComparison.Ordinal);

    private static void EnsureNumber(string number)
    {
        if (!IsValidNumber(number))
        {
            throw new DomainException("account.number_invalid", "Số hiệu tài khoản chỉ gồm chữ số, từ 3 đến 20 ký tự.");
        }
    }

    private static void EnsureName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("account.name_required", "Chưa nhập tên tài khoản.");
        }

        if (name.Trim().Length > NameMaxLength)
        {
            throw new DomainException("account.name_too_long", "Tên tài khoản tối đa 255 ký tự.");
        }
    }

    [GeneratedRegex("^[0-9]+$")]
    private static partial Regex DigitsOnly();
}

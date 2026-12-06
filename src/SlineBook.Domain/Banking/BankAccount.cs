using SlineBook.Domain.Common;

namespace SlineBook.Domain.Banking;

/// <summary>Values of a bank account of the business, as entered on the form.</summary>
public sealed record BankAccountInfo(
    string AccountNumber,
    string? AccountHolder,
    string? BankCode,
    string? BankName,
    string? Branch);

/// <summary>
/// A bank account of the business ("tài khoản ngân hàng của đơn vị"), linked 1-1 to a leaf account below 112
/// (ADR-041). That the linked account is a leaf below 112 and used by no other bank account is checked by the
/// Application, which can see the chart of accounts.
/// </summary>
public sealed class BankAccount : AuditableEntity
{
    public const int CodeMaxLength = 30;
    public const int AccountNumberMaxLength = 50;

    private BankAccount()
    {
    }

    public string Code { get; private set; } = string.Empty;

    /// <summary>Upper-case copy of <see cref="Code"/> with a unique index.</summary>
    public string CodeNormalized { get; private set; } = string.Empty;

    public string AccountNumber { get; private set; } = string.Empty;

    public string? AccountHolder { get; private set; }

    /// <summary>Code of the bank in the shared bank catalog (master database).</summary>
    public string? BankCode { get; private set; }

    public string? BankName { get; private set; }

    public string? Branch { get; private set; }

    /// <summary>The leaf account (below 112) that holds this bank account's balance.</summary>
    public Guid GlAccountId { get; private set; }

    public bool IsActive { get; private set; } = true;

    public string SearchText { get; private set; } = string.Empty;

    public static BankAccount Create(string code, Guid glAccountId, BankAccountInfo info)
    {
        var account = new BankAccount();
        account.SetCode(code);
        account.SetGlAccount(glAccountId);
        account.Update(info);
        return account;
    }

    public void SetCode(string code)
    {
        var value = (code ?? string.Empty).Trim();
        if (value.Length is 0 or > CodeMaxLength || value.Any(char.IsWhiteSpace))
        {
            throw new DomainException("bank_account.code_invalid", $"Mã tài khoản ngân hàng từ 1 đến {CodeMaxLength} ký tự, không có khoảng trắng.");
        }

        Code = value;
        CodeNormalized = value.ToUpperInvariant();
        RefreshSearchText();
    }

    public void SetGlAccount(Guid glAccountId)
    {
        if (glAccountId == Guid.Empty)
        {
            throw new DomainException("bank_account.gl_required", "Chưa chọn tài khoản kế toán của tài khoản ngân hàng.");
        }

        GlAccountId = glAccountId;
    }

    public void Update(BankAccountInfo info)
    {
        var number = (info.AccountNumber ?? string.Empty).Trim();
        if (number.Length is 0 or > AccountNumberMaxLength)
        {
            throw new DomainException("bank_account.number_invalid", $"Số tài khoản từ 1 đến {AccountNumberMaxLength} ký tự.");
        }

        AccountNumber = number;
        AccountHolder = Limit(info.AccountHolder, 200, "Chủ tài khoản");
        BankCode = Limit(info.BankCode, 20, "Mã ngân hàng");
        BankName = Limit(info.BankName, 300, "Tên ngân hàng");
        Branch = Limit(info.Branch, 200, "Chi nhánh");
        RefreshSearchText();
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;

    private static string? Limit(string? value, int max, string field)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length > max
            ? throw new DomainException("bank_account.field_too_long", $"{field} tối đa {max} ký tự.")
            : trimmed;
    }

    private void RefreshSearchText() =>
        SearchText = Common.SearchText.Normalize(string.Join(' ', new[] { Code, AccountNumber, AccountHolder, BankCode, BankName, Branch }.Where(v => !string.IsNullOrEmpty(v))));
}

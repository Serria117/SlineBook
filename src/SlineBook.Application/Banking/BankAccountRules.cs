using SlineBook.Domain.Accounts;
using SlineBook.Domain.Banking;

namespace SlineBook.Application.Banking;

/// <summary>Rules for linking own bank accounts to ledger accounts (ADR-041).</summary>
public static class BankAccountRules
{
    /// <summary>Deposit accounts: 112 and everything below it.</summary>
    public const string DepositPrefix = "112";

    /// <summary>Width of the suffix of an automatically created detail account (01 to 99).</summary>
    public const int ChildSuffixWidth = 2;

    public static bool IsDepositNumber(string number) => number.StartsWith(DepositPrefix, StringComparison.Ordinal);

    /// <summary>
    /// Next free number below <paramref name="parentNumber"/>: the parent number plus a two-digit suffix. A fixed
    /// width keeps numbers from starting with a sibling's number (which would make reports that add up by number
    /// prefix count a row twice). Returns null when 01 to 99 are all taken or the number would be too long.
    /// </summary>
    public static string? NextChildNumber(string parentNumber, IEnumerable<string> existingNumbers)
    {
        if (parentNumber.Length + ChildSuffixWidth > Account.NumberMaxLength)
        {
            return null;
        }

        var taken = existingNumbers.ToHashSet(StringComparer.Ordinal);
        for (var i = 1; i <= 99; i++)
        {
            var number = parentNumber + i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture);
            if (!taken.Contains(number))
            {
                return number;
            }
        }

        return null;
    }

    public static string DefaultChildName(BankAccountInfo info)
    {
        var bank = string.IsNullOrWhiteSpace(info.BankName) ? info.BankCode : info.BankName;
        var name = string.IsNullOrWhiteSpace(bank) ? $"Tiền gửi {info.AccountNumber}" : $"{bank} {info.AccountNumber}";
        return name.Length > Account.NameMaxLength ? name[..Account.NameMaxLength] : name;
    }
}

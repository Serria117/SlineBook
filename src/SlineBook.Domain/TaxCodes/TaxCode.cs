using System.Text.RegularExpressions;
using SlineBook.Domain.Common;

namespace SlineBook.Domain.TaxCodes;

/// <summary>
/// Vietnamese tax code (MST), format only (brief §7.3):
/// 10 digits, 10 digits + "-" + 3-digit branch (<c>0123456789-001</c>), or 12 digits (personal ID used as MST).
/// The checksum rule lives in a separate validator that is disabled by default.
/// </summary>
public sealed partial record TaxCode
{
    private TaxCode(string value) => Value = value;

    public string Value { get; }

    public TaxCodeKind Kind => Value.Length switch
    {
        10 => TaxCodeKind.Enterprise,
        14 => TaxCodeKind.Branch,
        _ => TaxCodeKind.PersonalId,
    };

    public static bool TryParse(string? input, out TaxCode? taxCode)
    {
        taxCode = null;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var value = input.Replace(" ", string.Empty, StringComparison.Ordinal).Trim();
        if (!FormatRegex().IsMatch(value))
        {
            return false;
        }

        taxCode = new TaxCode(value);
        return true;
    }

    public static TaxCode Parse(string input) =>
        TryParse(input, out var taxCode)
            ? taxCode!
            : throw new DomainException("tax_code.invalid_format", $"Invalid tax code format: '{input}'.");

    public override string ToString() => Value;

    [GeneratedRegex(@"^(\d{10}(-\d{3})?|\d{12})$", RegexOptions.CultureInvariant)]
    private static partial Regex FormatRegex();
}

public enum TaxCodeKind
{
    Enterprise,
    Branch,
    PersonalId,
}

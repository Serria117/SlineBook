using System.Globalization;
using SlineBook.Domain.Common;

namespace SlineBook.Domain.Partners;

/// <summary>
/// Automatic code of an entity type (brief §7.2): prefix + zero-padded number. The number is only advanced when a
/// record is saved with a code that follows the pattern.
/// </summary>
public sealed class CodeSequence
{
    public const string Customer = "partner.customer";
    public const string Supplier = "partner.supplier";
    public const string Employee = "partner.employee";

    private CodeSequence()
    {
    }

    public CodeSequence(string entityType, string prefix, int padding, long nextNumber = 1)
    {
        EntityType = entityType;
        Configure(prefix, padding, nextNumber);
    }

    public string EntityType { get; private set; } = string.Empty;

    public string Prefix { get; private set; } = string.Empty;

    public long NextNumber { get; private set; } = 1;

    public int Padding { get; private set; }

    public static string ForRole(PartnerRoleType role) => role switch
    {
        PartnerRoleType.Customer => Customer,
        PartnerRoleType.Supplier => Supplier,
        _ => Employee,
    };

    public void Configure(string prefix, int padding, long nextNumber)
    {
        var trimmed = (prefix ?? string.Empty).Trim();
        if (trimmed.Length > 10 || trimmed.Any(c => char.IsWhiteSpace(c) || char.IsDigit(c)))
        {
            throw new DomainException("sequence.prefix_invalid", "Tiền tố tối đa 10 ký tự, không chứa số hay khoảng trắng.");
        }

        if (padding is < 1 or > 10)
        {
            throw new DomainException("sequence.padding_invalid", "Số chữ số phải từ 1 đến 10.");
        }

        if (nextNumber < 1)
        {
            throw new DomainException("sequence.next_invalid", "Số tiếp theo phải lớn hơn 0.");
        }

        Prefix = trimmed;
        Padding = padding;
        NextNumber = nextNumber;
    }

    public string Format(long number) => Prefix + number.ToString(CultureInfo.InvariantCulture).PadLeft(Padding, '0');

    public string Next() => Format(NextNumber);

    /// <summary>Number of a code that follows the pattern (prefix, ignoring case, then at least <see cref="Padding"/> digits).</summary>
    public long? NumberOf(string code)
    {
        var value = code.Trim();
        if (!value.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var digits = value[Prefix.Length..];
        return digits.Length >= Padding && digits.Length <= 18 && digits.All(char.IsAsciiDigit)
            ? long.Parse(digits, CultureInfo.InvariantCulture)
            : null;
    }

    /// <summary>Called after a code was saved: moves the next number past it when it follows the pattern.</summary>
    public bool Consume(string code)
    {
        if (NumberOf(code) is { } number && number >= NextNumber)
        {
            NextNumber = number + 1;
            return true;
        }

        return false;
    }

    /// <summary>Defaults of the brief: KH + 5 digits, NCC + 4 digits, NV + 4 digits.</summary>
    public static IReadOnlyList<CodeSequence> Defaults() =>
    [
        new(Customer, "KH", 5),
        new(Supplier, "NCC", 4),
        new(Employee, "NV", 4),
    ];

    /// <summary>Entity type of the number sequence of a voucher type.</summary>
    public static string ForVoucher(Vouchers.VoucherType type) => "voucher." + type;

    /// <summary>Voucher numbers: type prefix + 5 digits, not reset by year (e.g. PC00125).</summary>
    public static IReadOnlyList<CodeSequence> VoucherDefaults() =>
        Enum.GetValues<Vouchers.VoucherType>()
            .Select(t => new CodeSequence(ForVoucher(t), Vouchers.VoucherTypeInfo.DefaultPrefix(t), 5))
            .ToList();
}

/// <summary>A named filter of a list screen saved by a user.</summary>
public sealed class SavedFilter : Entity
{
    private SavedFilter()
    {
    }

    public SavedFilter(string screen, string owner, string name, string json)
    {
        Screen = screen;
        Owner = owner;
        Name = PartnerRules.Required(name, 100, "filter.name_required", "Chưa nhập tên bộ lọc");
        Json = json;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public string Screen { get; private set; } = string.Empty;

    public string Owner { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string Json { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }
}

using System.Text.Json.Serialization;
using SlineBook.Domain.Accounts;

namespace SlineBook.Regimes.Format;

/// <summary>
/// An accounting regime package (brief §5): identification plus the chart of accounts of the regime and the
/// mapping of accounts that exist in other regimes but are abolished or booked elsewhere in this one (D11).
/// Built from the owner's v2 workbook by <c>SlineBook.DevTool import-regimes</c>; never edited by hand.
/// </summary>
public sealed record RegimePackage
{
    public const int CurrentFormat = 1;

    public int Format { get; init; } = CurrentFormat;

    public required string Code { get; init; }

    /// <summary>Package version (e.g. 2026.1). A dataset records the version it was created or upgraded with.</summary>
    public required string Version { get; init; }

    public required string Name { get; init; }

    public required string ShortName { get; init; }

    /// <summary>Source document the package was generated from.</summary>
    public string? Source { get; init; }

    public required IReadOnlyList<PackageAccount> Accounts { get; init; }

    public IReadOnlyList<AccountMapping> Mappings { get; init; } = [];

    public PackageAccount? FindAccount(string number) => Accounts.FirstOrDefault(a => a.Number == number);
}

/// <param name="Suggested">TT99 "(Doanh nghiệp tự chi tiết)" row: created only when the user opts in (D10).</param>
public sealed record PackageAccount(
    string Number,
    string Name,
    int Level,
    string? Parent,
    [property: JsonConverter(typeof(JsonStringEnumConverter<BalanceNature>))] BalanceNature Nature,
    [property: JsonConverter(typeof(JsonStringEnumConverter<AccountCategory>))] AccountCategory Category,
    bool Suggested = false);

public enum AccountMappingKind
{
    /// <summary>"(Bãi bỏ)": no longer used in this regime.</summary>
    Abolished = 1,

    /// <summary>"(Gộp vào TK 154)", "(Nằm trong TK 2112)", "(Chuyển sang TK 215)"…: booked in <see cref="AccountMapping.Target"/>.</summary>
    Redirected = 2,
}

/// <param name="Number">Account number used by another regime.</param>
/// <param name="Target">Account of this regime that takes over, when redirected.</param>
/// <param name="Note">Original text of the workbook cell.</param>
public sealed record AccountMapping(
    string Number,
    [property: JsonConverter(typeof(JsonStringEnumConverter<AccountMappingKind>))] AccountMappingKind Kind,
    string? Target,
    string Note);

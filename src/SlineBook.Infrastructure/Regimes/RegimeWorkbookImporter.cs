using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using SlineBook.Domain.Accounts;
using SlineBook.Regimes.Format;

namespace SlineBook.Infrastructure.Regimes;

/// <summary>
/// Builds the TT133, TT200 and TT99 packages from the owner's workbook
/// <c>Danh_muc_tai_khoan_ke_toan_TT133_TT200_TT99_v2.xlsx</c>, sheet "Danh mục Tổng hợp"
/// (columns: group, number, level, balance nature, then one name column per regime).
/// Cell markers in a regime column:
/// <list type="bullet">
/// <item>a name → the account exists in that regime;</item>
/// <item>"(Doanh nghiệp tự chi tiết)" → suggested detail account, named after TT200 (or TT133) (D10);</item>
/// <item>"(Không sử dụng)", "(Không mở cấp 2/3)" → not in the regime;</item>
/// <item>"(Bãi bỏ…)", "(Gộp vào/Nằm trong/Chuyển sang/Hạch toán ở TK n)" → account mapping (D11).</item>
/// </list>
/// Nothing is invented: an unknown marker or a malformed row stops the import.
/// </summary>
public static partial class RegimeWorkbookImporter
{
    public const string SummarySheet = "Danh mục Tổng hợp";
    public const string SuggestedMarker = "(Doanh nghiệp tự chi tiết)";

    private static readonly string[] NotUsedMarkers = ["(Không sử dụng)", "(Không mở cấp 2)", "(Không mở cấp 3)"];

    private static readonly (string Code, string Name, int Column)[] RegimeColumns =
    [
        ("TT133", "Thông tư 133/2016/TT-BTC", 5),
        ("TT200", "Thông tư 200/2014/TT-BTC", 6),
        ("TT99", "Thông tư 99/2025/TT-BTC", 7),
    ];

    private sealed record Row(int RowNumber, string Number, int Level, BalanceNature Nature, AccountCategory Category, string?[] Names);

    public static IReadOnlyList<RegimePackage> Import(string workbookPath, string version)
    {
        using var workbook = new XLWorkbook(workbookPath);
        var sheet = workbook.Worksheet(SummarySheet);
        var rows = ReadRows(sheet);
        var source = Path.GetFileName(workbookPath);

        var packages = new List<RegimePackage>();
        for (var r = 0; r < RegimeColumns.Length; r++)
        {
            packages.Add(BuildPackage(rows, r, version, source));
        }

        return packages;
    }

    private static List<Row> ReadRows(IXLWorksheet sheet)
    {
        var header = sheet.Row(4);
        Expect(header.Cell(2).GetString() == "Số hiệu TK" && header.Cell(4).GetString() == "Tính chất số dư", "unexpected header in row 4");
        for (var r = 0; r < RegimeColumns.Length; r++)
        {
            Expect(header.Cell(RegimeColumns[r].Column).GetString().StartsWith(RegimeColumns[r].Name, StringComparison.Ordinal),
                $"column {RegimeColumns[r].Column} is not {RegimeColumns[r].Name}");
        }

        var rows = new List<Row>();
        foreach (var row in sheet.RowsUsed().Where(x => x.RowNumber() > 4))
        {
            var number = row.Cell(2).GetString().Trim();
            if (number.Length == 0)
            {
                continue; // section heading ("1. Loại Tài khoản Tài sản…")
            }

            Expect(Account.IsValidNumber(number), $"row {row.RowNumber()}: invalid account number '{number}'");
            var levelText = row.Cell(3).GetString().Trim();
            var level = levelText.StartsWith("Cấp ", StringComparison.Ordinal)
                && int.TryParse(levelText[4..], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
            Expect(level > 0, $"row {row.RowNumber()}: invalid level '{levelText}'");
            Expect(level == number.Length - 2, $"row {row.RowNumber()}: level {level} does not match number {number}");

            var names = RegimeColumns.Select(c => NullIfEmpty(row.Cell(c.Column).GetString())).ToArray();
            rows.Add(new Row(row.RowNumber(), number, level, ParseNature(row.Cell(4).GetString(), row.RowNumber()), ParseCategory(row.Cell(1).GetString(), row.RowNumber()), names));
        }

        Expect(rows.Select(r => r.Number).Distinct(StringComparer.Ordinal).Count() == rows.Count, "duplicate account numbers");
        return rows;
    }

    private static RegimePackage BuildPackage(List<Row> rows, int regimeIndex, string version, string source)
    {
        var (code, name, _) = RegimeColumns[regimeIndex];
        var accounts = new List<PackageAccount>();
        var mappings = new List<AccountMapping>();
        var included = new HashSet<string>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            var cell = row.Names[regimeIndex];
            if (cell is null || NotUsedMarkers.Contains(cell))
            {
                continue;
            }

            if (cell == SuggestedMarker)
            {
                var suggestedName = row.Names[Array.FindIndex(RegimeColumns, c => c.Code == "TT200")] is { } n200 && !n200.StartsWith('(')
                    ? n200
                    : row.Names[Array.FindIndex(RegimeColumns, c => c.Code == "TT133")] is { } n133 && !n133.StartsWith('(')
                        ? n133
                        : throw new InvalidDataException($"row {row.RowNumber}: no name to suggest for {code} {row.Number}");
                accounts.Add(Account(row, suggestedName, suggested: true, included));
                continue;
            }

            if (cell.StartsWith('('))
            {
                mappings.Add(ParseMapping(row, cell, code));
                continue;
            }

            accounts.Add(Account(row, cell, suggested: false, included));
        }

        return new RegimePackage
        {
            Code = code,
            Version = version,
            Name = name,
            ShortName = code,
            Source = source,
            Accounts = accounts,
            Mappings = mappings,
        };

        static PackageAccount Account(Row row, string accountName, bool suggested, HashSet<string> included)
        {
            string? parent = null;
            if (row.Level > 1)
            {
                parent = row.Number[..^1];
                Expect(included.Contains(parent), $"row {row.RowNumber}: parent {parent} of {row.Number} is not in the regime");
            }

            included.Add(row.Number);
            return new PackageAccount(row.Number, accountName.Trim(), row.Level, parent, row.Nature, row.Category, suggested);
        }
    }

    private static AccountMapping ParseMapping(Row row, string cell, string code)
    {
        var target = TargetPattern().Match(cell);
        if (target.Success)
        {
            return new AccountMapping(row.Number, AccountMappingKind.Redirected, target.Groups[1].Value, cell);
        }

        Expect(cell == "(Bãi bỏ)", $"row {row.RowNumber}: unknown marker '{cell}' for {code}");
        return new AccountMapping(row.Number, AccountMappingKind.Abolished, null, cell);
    }

    private static BalanceNature ParseNature(string text, int row) => text.Trim() switch
    {
        "Dư Nợ" => BalanceNature.Debit,
        "Dư Có" => BalanceNature.Credit,
        "Lưỡng tính" => BalanceNature.Both,
        "Không có số dư cuối kỳ" => BalanceNature.None,
        _ => throw new InvalidDataException($"row {row}: unknown balance nature '{text}'"),
    };

    private static AccountCategory ParseCategory(string text, int row) => text.Trim() switch
    {
        "Tài sản" => AccountCategory.Asset,
        "Nợ phải trả" => AccountCategory.Liability,
        "Vốn chủ sở hữu" => AccountCategory.Equity,
        "Doanh thu, Chi phí & KQKD" => AccountCategory.IncomeStatement,
        _ => throw new InvalidDataException($"row {row}: unknown account group '{text}'"),
    };

    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void Expect(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidDataException($"Regime workbook: {message}.");
        }
    }

    // "(Gộp vào TK 154)", "(Nằm trong TK 2112)", "(Chuyển sang TK 215)", "(Hạch toán ở TK 244)", "(Bãi bỏ - ghi thẳng vào 511)".
    [GeneratedRegex(@"(?:TK|vào)\s+(\d{3,6})\)$")]
    private static partial Regex TargetPattern();
}

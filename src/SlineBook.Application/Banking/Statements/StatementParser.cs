using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SlineBook.Domain.Common;

namespace SlineBook.Application.Banking.Statements;

/// <summary>One transaction in the common shape every layout is read into.</summary>
/// <param name="Row">Row number in the workbook, to point at a problem.</param>
public sealed record ParsedLine(
    int Row,
    DateOnly PostingDate,
    DateOnly TransactionDate,
    TimeOnly? TransactionTime,
    string? Reference,
    decimal MoneyIn,
    decimal MoneyOut,
    decimal Fee,
    decimal FeeVat,
    decimal? Balance,
    string? CounterBank,
    string? CounterAccount,
    string? CounterName,
    string Description)
{
    /// <summary>What the transaction did to the balance.</summary>
    public decimal Net => MoneyIn - MoneyOut - Fee - FeeVat;
}

/// <summary>A statement read from a workbook; lines are in the order the bank booked them, oldest first.</summary>
/// <param name="Errors">Reasons the statement must not be imported.</param>
/// <param name="BalanceChecked">False when the file gives nothing to check the amounts against.</param>
public sealed record ParsedStatement(
    StatementLayout Layout,
    string? AccountNumber,
    string? TaxCode,
    string? Currency,
    DateOnly? PeriodFrom,
    DateOnly? PeriodTo,
    decimal? OpeningBalance,
    decimal? ClosingBalance,
    IReadOnlyList<ParsedLine> Lines,
    IReadOnlyList<string> Errors,
    bool BalanceChecked);

/// <summary>Reads a sheet with a layout. Pure, so every rule can be tested without a workbook.</summary>
public static partial class StatementParser
{
    private const int HeaderSearchRows = 60;
    private const int MaxErrors = 5;
    private const decimal Tolerance = 0.5m;

    private sealed record Header(StatementLayout Layout, int Index, IReadOnlyDictionary<StatementField, int> Columns);

    /// <summary>The layout that fits the sheet best; null when none fits.</summary>
    public static StatementLayout? Detect(SheetGrid grid, IEnumerable<StatementLayout> layouts)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(layouts);
        StatementLayout? best = null;
        var bestScore = 0;
        foreach (var layout in layouts)
        {
            // The first layout wins a tie: built-in layouts are listed before the user's own.
            if (FindHeader(grid, layout) is { } header && header.Columns.Count > bestScore && HasSignature(grid, header, layout))
            {
                best = layout;
                bestScore = header.Columns.Count;
            }
        }

        return best;
    }

    /// <summary>Null when the sheet has no title row that fits the layout.</summary>
    public static ParsedStatement? Parse(SheetGrid grid, StatementLayout layout)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(layout);
        if (FindHeader(grid, layout) is not { } header)
        {
            return null;
        }

        var errors = new List<string>();
        var lines = new List<ParsedLine>();
        var lastDataIndex = header.Index;
        for (var i = header.Index + 1; i < grid.Rows.Count; i++)
        {
            if (ReadLine(grid.Rows[i], header.Columns, errors) is { } line)
            {
                lines.Add(line);
                lastDataIndex = i;
            }
        }

        // Account, balances and period are printed above the table or below it.
        var outside = grid.Rows.Take(header.Index).Concat(grid.Rows.Skip(lastDataIndex + 1)).ToList();
        var opening = FindValue(outside, ReadAmountText, "opening balance", "so du dau");
        var closing = FindValue(outside, ReadAmountText, "closing balance", "so du cuoi");
        var ordered = Order(lines);
        var balanceChecked = CheckBalances(ordered, opening, closing, errors);
        if (lines.Count == 0)
        {
            errors.Add(StatementTexts.NoLines);
        }

        return new ParsedStatement(
            layout,
            FindValue(outside, ReadAccountText, "account number", "account no", "so tai khoan"),
            layout.ReadsTaxCode ? FindValue(outside, ReadTaxCodeText, "tax code", "tax identification", "ma so thue") : null,
            FindValue(outside, ReadCurrencyText, "currency", "loai tien"),
            FindValue(outside, ReadDateText, "tu ngay", "/from", "from:") ?? (ordered.Count > 0 ? ordered.Min(l => l.PostingDate) : null),
            FindValue(outside, ReadDateText, "den ngay", "/to", "to:") ?? (ordered.Count > 0 ? ordered.Max(l => l.PostingDate) : null),
            opening ?? (ordered is [{ Balance: { } first } head, ..] ? first - head.Net : null),
            closing ?? (ordered is [.., { Balance: { } last }] ? last : null),
            ordered,
            errors.Take(MaxErrors).ToList(),
            balanceChecked);
    }

    /// <summary>
    /// Lower case without diacritics, white space as one space, one output character per input character before the
    /// spaces are merged.
    /// </summary>
    public static string Fold(string? text) => MergeSpaces().Replace(FoldKeepingLength(text ?? string.Empty), " ").Trim();

    private static string FoldKeepingLength(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormC))
        {
            if (char.IsWhiteSpace(c))
            {
                builder.Append(' ');
                continue;
            }

            var folded = SearchText.Normalize(c.ToString());
            builder.Append(folded.Length == 1 ? folded[0] : c);
        }

        return builder.ToString();
    }

    private static Header? FindHeader(SheetGrid grid, StatementLayout layout)
    {
        for (var i = 0; i < Math.Min(grid.Rows.Count, HeaderSearchRows); i++)
        {
            var titles = grid.Rows[i].Cells.OrderBy(c => c.Key).Select(c => (Column: c.Key, Title: Fold(c.Value.Text))).ToList();
            var columns = new Dictionary<StatementField, int>();
            foreach (var (field, wanted) in layout.Columns)
            {
                var title = Fold(wanted);
                var match = titles.FirstOrDefault(t => layout.ExactTitles ? t.Title == title : t.Title.Contains(title, StringComparison.Ordinal));
                if (title.Length > 0 && match.Column > 0)
                {
                    columns[field] = match.Column;
                }
            }

            var complete = (columns.ContainsKey(StatementField.TransactionTime) || columns.ContainsKey(StatementField.PostingDate))
                && (columns.ContainsKey(StatementField.Debit) || columns.ContainsKey(StatementField.Credit))
                && columns.ContainsKey(StatementField.Description)
                && (!layout.ExactTitles || columns.Count == layout.Columns.Count);
            if (complete)
            {
                return new Header(layout, i, columns);
            }
        }

        return null;
    }

    private static bool HasSignature(SheetGrid grid, Header header, StatementLayout layout)
    {
        if (layout.Signatures.Count == 0)
        {
            return true;
        }

        // Transaction rows name other banks all the time, so only the rows that are not transactions count.
        var date = DateColumn(header.Columns);
        var text = Fold(string.Join(' ', grid.Rows
            .Where((row, i) => i < header.Index || (i > header.Index && ReadDate(row, date) is null))
            .SelectMany(row => row.Cells.Values.Select(c => c.Text))
            .Prepend(grid.SheetName)));
        return layout.Signatures.Any(s => text.Contains(s, StringComparison.Ordinal));
    }

    private static int DateColumn(IReadOnlyDictionary<StatementField, int> columns) =>
        columns.TryGetValue(StatementField.TransactionTime, out var time) ? time : columns[StatementField.PostingDate];

    private static (DateOnly Date, TimeOnly? Time)? ReadDate(SheetRow row, int column) =>
        row.Cells.TryGetValue(column, out var cell) && cell.Number is null && LeadingDate().Match(cell.Text.Trim()) is { Success: true } match
            ? ToDate(match)
            : null;

    private static (DateOnly Date, TimeOnly? Time)? ToDate(Match match)
    {
        var iso = match.Groups["y2"].Success;
        var year = int.Parse(match.Groups[iso ? "y2" : "y1"].Value, CultureInfo.InvariantCulture);
        var month = int.Parse(match.Groups[iso ? "m2" : "m1"].Value, CultureInfo.InvariantCulture);
        var day = int.Parse(match.Groups[iso ? "d2" : "d1"].Value, CultureInfo.InvariantCulture);
        if (year is < 1900 or > 2100 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
        {
            return null;
        }

        TimeOnly? time = match.Groups["t"].Success && TimeOnly.TryParse(match.Groups["t"].Value, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
        return (new DateOnly(year, month, day), time);
    }

    private static ParsedLine? ReadLine(SheetRow row, IReadOnlyDictionary<StatementField, int> columns, List<string> errors)
    {
        var dateColumn = DateColumn(columns);
        if (ReadDate(row, dateColumn) is not { } transaction)
        {
            return null;
        }

        var posting = columns.TryGetValue(StatementField.PostingDate, out var postingColumn) && ReadDate(row, postingColumn) is { } booked
            ? booked.Date
            : transaction.Date;

        var credit = Amount(StatementField.Credit);
        var debit = Amount(StatementField.Debit);
        var fee = Amount(StatementField.Fee);
        var vat = Amount(StatementField.FeeVat);

        // Debit and credit columns say the direction themselves, whatever sign the bank prints. In the fee and VAT
        // columns a negative amount is a charge and a positive one money received.
        var moneyIn = Math.Abs(credit) + Math.Max(fee, 0m) + Math.Max(vat, 0m);
        var moneyOut = Math.Abs(debit);
        var charge = Math.Max(-fee, 0m);
        var chargeVat = Math.Max(-vat, 0m);
        if (moneyIn == 0m && moneyOut == 0m && charge == 0m && chargeVat == 0m)
        {
            return null;
        }

        var reference = Text(StatementField.Reference);
        if (reference is not null && columns[StatementField.Reference] == dateColumn)
        {
            // One cell holds "date / document number".
            reference = LeadingDate().Replace(reference, string.Empty).Trim(' ', '/', '-') is { Length: > 0 } rest ? rest : null;
        }

        return new ParsedLine(
            row.Number, posting, transaction.Date, transaction.Time, reference, moneyIn, moneyOut, charge, chargeVat,
            columns.TryGetValue(StatementField.Balance, out var balanceColumn) && row.Cells.ContainsKey(balanceColumn) ? Amount(StatementField.Balance) : null,
            Text(StatementField.CounterBank), Text(StatementField.CounterAccount), Text(StatementField.CounterName),
            Text(StatementField.Description) ?? string.Empty);

        decimal Amount(StatementField field)
        {
            if (!columns.TryGetValue(field, out var column) || !row.Cells.TryGetValue(column, out var cell))
            {
                return 0m;
            }

            if (cell.Number is { } number)
            {
                return number;
            }

            if (ParseAmount(cell.Text) is { } parsed)
            {
                return parsed;
            }

            errors.Add(string.Format(CultureInfo.InvariantCulture, StatementTexts.BadAmount, row.Number, cell.Text));
            return 0m;
        }

        string? Text(StatementField field) =>
            columns.TryGetValue(field, out var column) && row.Cells.TryGetValue(column, out var cell)
                && MergeSpaces().Replace(cell.Text, " ").Trim() is { Length: > 0 } value
                    ? value
                    : null;
    }

    /// <summary>
    /// An amount written as text, with either "1,234,567.89" or "1.234.567,89" grouping. VND statements group by
    /// three, so a separator followed by exactly three digits is a thousands separator. Null when it is no number.
    /// </summary>
    public static decimal? ParseAmount(string? text)
    {
        var value = (text ?? string.Empty).Replace("VND", string.Empty, StringComparison.OrdinalIgnoreCase).Replace(" ", string.Empty, StringComparison.Ordinal).Trim();
        if (value.Length == 0 || value == "-")
        {
            return 0m;
        }

        if (CommaGrouped().IsMatch(value))
        {
            value = value.Replace(",", string.Empty, StringComparison.Ordinal);
        }
        else if (DotGrouped().IsMatch(value))
        {
            value = value.Replace(".", string.Empty, StringComparison.Ordinal).Replace(',', '.');
        }
        else
        {
            value = value.Replace(',', '.');
        }

        return decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    /// <summary>Banks list oldest or newest first; the running balance, then the dates, tell which.</summary>
    private static List<ParsedLine> Order(List<ParsedLine> lines)
    {
        if (lines.Count < 2)
        {
            return lines;
        }

        var reversed = lines.AsEnumerable().Reverse().ToList();
        var asIs = Breaks(lines).Count();
        var other = Breaks(reversed).Count();
        if (asIs != other)
        {
            return asIs < other ? lines : reversed;
        }

        var first = lines[0];
        var last = lines[^1];
        return (first.TransactionDate, first.TransactionTime).CompareTo((last.TransactionDate, last.TransactionTime)) <= 0 ? lines : reversed;
    }

    private static IEnumerable<ParsedLine> Breaks(List<ParsedLine> lines)
    {
        for (var i = 1; i < lines.Count; i++)
        {
            if (lines[i - 1].Balance is { } before && lines[i].Balance is { } after && Math.Abs(before + lines[i].Net - after) > Tolerance)
            {
                yield return lines[i];
            }
        }
    }

    private static bool CheckBalances(List<ParsedLine> lines, decimal? opening, decimal? closing, List<string> errors)
    {
        if (lines.Count == 0)
        {
            return false;
        }

        var running = lines.All(l => l.Balance is not null);
        if (running)
        {
            foreach (var line in Breaks(lines).Take(MaxErrors))
            {
                errors.Add(string.Format(CultureInfo.InvariantCulture, StatementTexts.BalanceBreak, line.Row));
            }

            if (opening is { } start && Math.Abs(start + lines[0].Net - lines[0].Balance!.Value) > Tolerance)
            {
                errors.Add(StatementTexts.OpeningMismatch);
            }

            if (closing is { } end && Math.Abs(lines[^1].Balance!.Value - end) > Tolerance)
            {
                errors.Add(StatementTexts.ClosingMismatch);
            }

            return true;
        }

        if (opening is { } from && closing is { } to)
        {
            if (Math.Abs(from + lines.Sum(l => l.Net) - to) > Tolerance)
            {
                errors.Add(StatementTexts.ClosingMismatch);
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// The value printed after a label: in the same cell, otherwise in the next filled cell of the row. Labels are
    /// tried in order.
    /// </summary>
    private static T? FindValue<T>(IReadOnlyList<SheetRow> rows, Func<string, T?> read, params string[] labels)
    {
        foreach (var label in labels)
        {
            foreach (var row in rows)
            {
                var cells = row.Cells.OrderBy(c => c.Key).Select(c => c.Value.Text).ToList();
                for (var i = 0; i < cells.Count; i++)
                {
                    var composed = cells[i].Normalize(NormalizationForm.FormC);
                    var at = FoldKeepingLength(composed).IndexOf(label, StringComparison.Ordinal);
                    if (at < 0)
                    {
                        continue;
                    }

                    if (read(composed[(at + label.Length)..]) is { } inline)
                    {
                        return inline;
                    }

                    if (i + 1 < cells.Count && read(cells[i + 1]) is { } next)
                    {
                        return next;
                    }
                }
            }
        }

        return default;
    }

    private static decimal? ReadAmountText(string text) =>
        NumberToken().Match(text) is { Success: true } match ? ParseAmount(match.Value.TrimEnd('.', ',')) : null;

    private static string? ReadAccountText(string text) => AccountToken().Match(text) is { Success: true } match ? match.Value : null;

    private static string? ReadTaxCodeText(string text) => TaxCodeToken().Match(text) is { Success: true } match ? match.Value : null;

    private static string? ReadCurrencyText(string text) => CurrencyToken().Match(text) is { Success: true } match ? match.Value : null;

    private static DateOnly? ReadDateText(string text) =>
        AnyDate().Match(text) is { Success: true } match ? ToDate(match)?.Date : null;

    private const string DateRegex = @"(?:(?<d1>\d{1,2})[/-](?<m1>\d{1,2})[/-](?<y1>\d{4})|(?<y2>\d{4})-(?<m2>\d{2})-(?<d2>\d{2}))(?:\s+(?<t>\d{1,2}:\d{2}(?::\d{2})?))?";

    [GeneratedRegex("^" + DateRegex)]
    private static partial Regex LeadingDate();

    [GeneratedRegex(DateRegex)]
    private static partial Regex AnyDate();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MergeSpaces();

    [GeneratedRegex(@"^-?\d{1,3}(,\d{3})+(\.\d+)?$")]
    private static partial Regex CommaGrouped();

    [GeneratedRegex(@"^-?\d{1,3}(\.\d{3})+(,\d+)?$")]
    private static partial Regex DotGrouped();

    [GeneratedRegex(@"-?\d[\d.,]*")]
    private static partial Regex NumberToken();

    [GeneratedRegex(@"\d{6,}")]
    private static partial Regex AccountToken();

    [GeneratedRegex(@"\d{10}(-\d{3})?")]
    private static partial Regex TaxCodeToken();

    [GeneratedRegex(@"\b[A-Z]{3}\b")]
    private static partial Regex CurrencyToken();
}

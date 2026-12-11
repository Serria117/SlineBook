using System.Globalization;
using ClosedXML.Excel;
using SlineBook.Application.EInvoices;
using SlineBook.Domain.EInvoices;
using SlineBook.Infrastructure.Portal.Gdt;

namespace SlineBook.Infrastructure.EInvoices;

/// <summary>
/// Reads the invoice list workbook exported by SlineEtax (ADR-059): a summary and a detail sheet for each direction,
/// the exporting company in the first cell, the column titles on one row. Columns are found by title.
/// The workbook has no template code, item code, address or tax authority code, and is not the original invoice.
/// </summary>
public sealed class EInvoiceExcelReader : IEInvoiceReader
{
    private const int MaxFileBytes = 20 * 1024 * 1024;
    private const int HeaderSearchRows = 15;
    private const string NumberColumn = "Số hóa đơn";

    private const string TooLarge = "Tệp Excel quá lớn.";
    private const string NotExport = "Không phải tệp Excel bảng kê xuất từ SlineEtax.";
    private const string NoCompany = "Không đọc được mã số thuế đơn vị ở đầu bảng kê.";
    private const string BadDate = "Không đọc được ngày lập.";

    public IReadOnlyList<ReadEInvoice> Read(EInvoiceSourceFile file)
    {
        if (file.Content.Length > MaxFileBytes)
        {
            return [Failed(file.FileName, TooLarge)];
        }

        try
        {
            using var stream = new MemoryStream(file.Content, writable: false);
            using var workbook = new XLWorkbook(stream);
            var result = new List<ReadEInvoice>();
            var found = false;
            foreach (var (prefix, isSale) in new[] { ("DauVao", false), ("DauRa", true) })
            {
                if (!workbook.TryGetWorksheet(prefix + "_TongHop", out var summary)
                    || !workbook.TryGetWorksheet(prefix + "_ChiTiet", out var detail))
                {
                    continue;
                }

                found = true;
                ReadDirection(file.FileName, summary, detail, isSale, result);
            }

            return found ? result : [Failed(file.FileName, NotExport)];
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // ClosedXML throws many unrelated types for a damaged or foreign file.
            return [Failed(file.FileName, NotExport)];
        }
    }

    private static void ReadDirection(string fileName, IXLWorksheet summary, IXLWorksheet detail, bool isSale, List<ReadEInvoice> result)
    {
        var headers = Table(summary);
        if (headers is null)
        {
            result.Add(Failed(fileName, NotExport));
            return;
        }

        if (headers.Rows.Count == 0)
        {
            return;
        }

        // "Company name - tax code"
        var owner = summary.Cell(1, 1).GetString();
        var cut = owner.LastIndexOf(" - ", StringComparison.Ordinal);
        var companyTaxCode = cut < 0 ? string.Empty : EInvoice.NormalizeTaxCode(owner[(cut + 3)..]);
        if (companyTaxCode.Length == 0)
        {
            result.Add(Failed(fileName, NoCompany));
            return;
        }

        var companyName = owner[..cut].Trim();
        var lines = Table(detail);
        // A sale is numbered by the company alone; a purchase number is only unique per seller.
        var linesByInvoice = (lines?.Rows ?? [])
            .ToLookup(r => (Number: EInvoice.NormalizeInvoiceNo(lines!.Text(r, NumberColumn)), Series: lines.Text(r, "Ký hiệu"),
                TaxCode: isSale ? string.Empty : EInvoice.NormalizeTaxCode(lines.Text(r, "Mã số thuế"))));

        var partner = isSale ? "người mua" : "người bán";
        var netColumn = isSale ? "Giá bán trước thuế (nguyên tệ)" : "Giá mua trước thuế (nguyên tệ)";
        foreach (var row in headers.Rows)
        {
            var number = EInvoice.NormalizeInvoiceNo(headers.Text(row, NumberColumn));
            var series = headers.Text(row, "Ký hiệu");
            var name = $"{fileName} · {series} {number}";
            if (headers.Date(row, "Ngày lập") is not { } date)
            {
                result.Add(Failed(name, BadDate));
                continue;
            }

            var taxCode = EInvoice.NormalizeTaxCode(headers.Text(row, "MST " + partner));
            var partnerName = headers.Text(row, "Tên " + partner);
            var missing = !headers.Text(row, "Tình trạng chi tiết").StartsWith("Có", StringComparison.OrdinalIgnoreCase);
            var rows = missing ? [] : linesByInvoice[(number, series, isSale ? string.Empty : taxCode)].ToList();
            missing |= rows.Count == 0;

            var contentLines = new List<EInvoiceLineContent>();
            var groups = new List<(string Rate, decimal Amount, decimal Tax)>();
            foreach (var line in rows)
            {
                var nature = Nature(lines!.Text(line, "Tính chất"));
                var amount = lines.Number(line, "Giá mua trước thuế (nguyên tệ)") ?? 0m;
                var tax = lines.Number(line, "Thuế GTGT (nguyên tệ)") ?? 0m;
                var rate = lines.Text(line, "Loại thuế suất");

                // The export shows a discount line as negative; the invoice itself (XML) carries it positive.
                var isDiscount = nature == EInvoiceLineNature.CommercialDiscount;
                contentLines.Add(new EInvoiceLineContent(
                    contentLines.Count + 1, nature, null, lines.Text(line, "Hàng hóa/dịch vụ"), Null(lines.Text(line, "Đơn vị tính")),
                    lines.Number(line, "Số lượng"), lines.Number(line, "Đơn giá (nguyên tệ)"), null,
                    Math.Abs(lines.Number(line, "Chiết khấu") ?? 0m), isDiscount ? Math.Abs(amount) : amount, Null(rate)));

                if (nature != EInvoiceLineNature.Note && rate.Length > 0)
                {
                    var signed = isDiscount ? -Math.Abs(amount) : amount;
                    var signedTax = isDiscount ? -Math.Abs(tax) : tax;
                    var at = groups.FindIndex(g => g.Rate == rate);
                    if (at < 0)
                    {
                        groups.Add((rate, signed, signedTax));
                    }
                    else
                    {
                        groups[at] = (rate, groups[at].Amount + signed, groups[at].Tax + signedTax);
                    }
                }
            }

            var totalBeforeTax = headers.Number(row, netColumn) ?? 0m;
            var totalTax = headers.Number(row, "Thuế GTGT (nguyên tệ)") ?? 0m;
            var status = headers.Text(row, "Trạng thái").ToUpperInvariant();
            var issues = EInvoiceIssues.None;
            if (missing)
            {
                issues |= EInvoiceIssues.MissingDetail;
            }

            if (status.Contains("HỦY", StringComparison.Ordinal))
            {
                issues |= EInvoiceIssues.Canceled;
            }

            if (status.Contains("BỊ THAY THẾ", StringComparison.Ordinal))
            {
                issues |= EInvoiceIssues.Replaced;
            }

            // "Hóa đơn thay thế" / "Hóa đơn điều chỉnh" are the later documents; "bị điều chỉnh" is an ordinary original.
            var relation = status.EndsWith("ĐƠN THAY THẾ", StringComparison.Ordinal) ? EInvoiceRelation.Replacement
                : status.EndsWith("ĐƠN ĐIỀU CHỈNH", StringComparison.Ordinal) ? EInvoiceRelation.Adjustment
                : EInvoiceRelation.None;

            var currency = headers.Text(row, "Tiền tệ gốc");
            var content = new EInvoiceContent(
                null,
                string.Empty,
                series,
                number,
                date,
                null,
                currency.Length == 0 ? "VND" : currency,
                headers.Number(row, "Tỷ giá") ?? 1m,
                null,
                isSale ? companyTaxCode : taxCode,
                isSale ? companyName : partnerName,
                null,
                isSale ? Null(taxCode) : companyTaxCode,
                isSale ? Null(partnerName) : companyName,
                totalBeforeTax,
                totalTax,
                headers.Number(row, "Phí (nguyên tệ)") ?? 0m,
                headers.Number(row, "Thành tiền (nguyên tệ)") ?? 0m,
                relation == EInvoiceRelation.None ? null : new EInvoiceRelatedContent(relation, null, null, null, null),
                contentLines,
                Taxes(groups, totalTax),
                FromSpreadsheet: true,
                SourceIssues: issues);

            result.Add(new ReadEInvoice(name, [], content, null, EInvoiceSourceKind.Spreadsheet));
        }
    }

    /// <summary>The workbook gives tax per line, unrounded; the groups are rounded to add up to the invoice's tax.</summary>
    private static List<EInvoiceTaxContent> Taxes(List<(string Rate, decimal Amount, decimal Tax)> groups, decimal totalTax)
    {
        var taxes = groups
            .Select(g => new EInvoiceTaxContent(g.Rate, g.Amount, Math.Round(g.Tax, 0, MidpointRounding.AwayFromZero)))
            .ToList();
        var difference = totalTax - taxes.Sum(t => t.TaxAmount);
        if (difference != 0m && Math.Abs(difference) <= taxes.Count + 1)
        {
            var at = taxes.FindIndex(t => t.TaxAmount == taxes.Max(x => x.TaxAmount));
            taxes[at] = taxes[at] with { TaxAmount = taxes[at].TaxAmount + difference };
        }

        return taxes;
    }

    private static int Nature(string text) => text.Trim().ToUpperInvariant() switch
    {
        "KHUYẾN MẠI" => EInvoiceLineNature.Promotion,
        "CHIẾT KHẤU THƯƠNG MẠI" => EInvoiceLineNature.CommercialDiscount,
        "GHI CHÚ, DIỄN GIẢI" => EInvoiceLineNature.Note,
        "HÀNG HÓA ĐẶC TRƯNG" => EInvoiceLineNature.Characteristic,
        _ => EInvoiceLineNature.Goods,
    };

    private static string? Null(string value) => value.Length == 0 ? null : value;

    private static ReadEInvoice Failed(string name, string reason) => new(name, [], null, reason);

    private static SheetTable? Table(IXLWorksheet sheet)
    {
        for (var row = 1; row <= HeaderSearchRows; row++)
        {
            if (sheet.Cell(row, 1).GetString().Trim() != NumberColumn)
            {
                continue;
            }

            var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var cell in sheet.Row(row).CellsUsed())
            {
                columns.TryAdd(cell.GetString().Trim(), cell.Address.ColumnNumber);
            }

            var last = sheet.LastRowUsed()?.RowNumber() ?? row;
            var rows = new List<IXLRow>();
            for (var data = row + 1; data <= last; data++)
            {
                var candidate = sheet.Row(data);
                if (!candidate.Cell(1).IsEmpty() && columns.TryGetValue("Ký hiệu", out var series) && !candidate.Cell(series).IsEmpty())
                {
                    rows.Add(candidate);
                }
            }

            return new SheetTable(columns, rows);
        }

        return null;
    }

    private sealed class SheetTable(Dictionary<string, int> columns, List<IXLRow> rows)
    {
        public List<IXLRow> Rows { get; } = rows;

        public string Text(IXLRow row, string column) =>
            columns.TryGetValue(column, out var at) ? row.Cell(at).GetString().Trim() : string.Empty;

        /// <summary>An empty cell means "no data", not zero.</summary>
        public decimal? Number(IXLRow row, string column)
        {
            if (!columns.TryGetValue(column, out var at))
            {
                return null;
            }

            var cell = row.Cell(at);
            if (cell.Value.IsNumber)
            {
                return (decimal)cell.Value.GetNumber();
            }

            return decimal.TryParse(cell.GetString().Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
        }

        public DateOnly? Date(IXLRow row, string column)
        {
            if (!columns.TryGetValue(column, out var at))
            {
                return null;
            }

            var cell = row.Cell(at);
            if (cell.Value.IsDateTime)
            {
                return DateOnly.FromDateTime(cell.Value.GetDateTime());
            }

            if (cell.Value.IsNumber)
            {
                return DateOnly.FromDateTime(DateTime.FromOADate(cell.Value.GetNumber()));
            }

            return DateOnly.TryParseExact(cell.GetString().Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date
                : null;
        }
    }
}

/// <summary>Picks the reader by file type: SlineEtax workbook, the portal's detail JSON, otherwise XML or a ZIP.</summary>
public sealed class EInvoiceFileReader : IEInvoiceReader
{
    private readonly EInvoiceXmlReader _xml = new();
    private readonly EInvoiceExcelReader _excel = new();

    public IReadOnlyList<ReadEInvoice> Read(EInvoiceSourceFile file) => file.FileName switch
    {
        var name when name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) => _excel.Read(file),
        var name when name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) => [PortalInvoiceJsonReader.Read(file.FileName, file.Content)],
        _ => _xml.Read(file),
    };
}

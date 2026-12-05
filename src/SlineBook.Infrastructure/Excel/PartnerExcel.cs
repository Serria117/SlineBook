using System.Globalization;
using ClosedXML.Excel;
using SlineBook.Application.Partners;
using SlineBook.Domain.Common;
using SlineBook.Domain.Partners;

namespace SlineBook.Infrastructure.Excel;

/// <summary>
/// Partner workbook in one fixed layout (template, export, import, error report): row 1 title, row 3 headers,
/// data from row 4. Columns are matched by header text, so the user may reorder them.
/// </summary>
public sealed class PartnerExcel : IPartnerExcel
{
    private const int HeaderRow = 3;

    private static readonly (string Header, string Hint, Func<PartnerExcelRow, string?> Get)[] Columns =
    [
        ("Mã", "Để trống để tự sinh mã", r => r.Code),
        ("Loại", "Tổ chức hoặc Cá nhân", r => r.Kind),
        ("Tên", "Bắt buộc", r => r.Name),
        ("Tên viết tắt", string.Empty, r => r.ShortName),
        ("Mã số thuế", "10 số, 0123456789-001 hoặc 12 số", r => r.TaxCode),
        ("Mã ĐVQHNS", string.Empty, r => r.BudgetUnitCode),
        ("Địa chỉ", string.Empty, r => r.Address),
        ("Mã tỉnh/TP", string.Empty, r => r.ProvinceCode),
        ("Mã phường/xã", string.Empty, r => r.WardCode),
        ("Điện thoại", string.Empty, r => r.Phone),
        ("Email", string.Empty, r => r.Email),
        ("Email nhận hóa đơn", string.Empty, r => r.InvoiceEmail),
        ("Website", string.Empty, r => r.Website),
        ("Mã nhóm", "Mã nhóm đã khai báo", r => r.GroupCode),
        ("TK công nợ", "Để trống: theo nhóm", r => r.AccountCode),
        ("Hạn nợ (ngày)", "Để trống: theo nhóm", r => r.PaymentTermDays),
        ("Hạn mức nợ", "Để trống: theo nhóm", r => r.CreditLimit),
        ("Ghi chú", string.Empty, r => r.Note),
    ];

    public byte[] Template(PartnerRoleType role)
    {
        using var workbook = new XLWorkbook();
        var sheet = Prepare(workbook, role, $"Mẫu nhập danh mục {PartnerTexts.Role(role).ToLowerInvariant()}");
        for (var c = 0; c < Columns.Length; c++)
        {
            sheet.Cell(2, c + 1).Value = Columns[c].Hint;
        }

        sheet.Row(2).Style.Font.Italic = true;
        sheet.Row(2).Style.Font.FontColor = XLColor.Gray;
        return Save(workbook, sheet);
    }

    public byte[] Export(PartnerRoleType role, IReadOnlyList<PartnerExcelRow> rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = Prepare(workbook, role, $"Danh sách {PartnerTexts.Role(role).ToLowerInvariant()}");
        Fill(sheet, rows);
        return Save(workbook, sheet);
    }

    public byte[] ErrorReport(PartnerRoleType role, IReadOnlyList<PartnerExcelRow> rows, IReadOnlyList<ImportIssue> issues)
    {
        using var workbook = new XLWorkbook();
        var sheet = Prepare(workbook, role, $"Kết quả kiểm tra nhập {PartnerTexts.Role(role).ToLowerInvariant()}");
        var issueColumn = Columns.Length + 1;
        sheet.Cell(HeaderRow, issueColumn).Value = "Lỗi / cảnh báo";
        sheet.Cell(HeaderRow, issueColumn).Style.Font.Bold = true;
        var byRow = issues.ToLookup(i => i.RowNumber);
        var excelRow = HeaderRow + 1;
        foreach (var row in rows)
        {
            for (var c = 0; c < Columns.Length; c++)
            {
                sheet.Cell(excelRow, c + 1).Value = Columns[c].Get(row) ?? string.Empty;
            }

            var rowIssues = byRow[row.RowNumber].ToList();
            if (rowIssues.Count > 0)
            {
                var cell = sheet.Cell(excelRow, issueColumn);
                cell.Value = string.Join("; ", rowIssues.Select(i => (i.IsWarning ? "Cảnh báo: " : string.Empty) + i.Message));
                cell.Style.Font.FontColor = rowIssues.Any(i => !i.IsWarning) ? XLColor.Red : XLColor.DarkOrange;
            }

            excelRow++;
        }

        return Save(workbook, sheet);
    }

    public IReadOnlyList<PartnerExcelRow> Read(Stream workbook)
    {
        XLWorkbook book;
        try
        {
            book = new XLWorkbook(workbook);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new InvalidDataException("Không đọc được file Excel (.xlsx).", ex);
        }

        using (book)
        {
            var sheet = book.Worksheets.First();
            var headerRow = FindHeaderRow(sheet) ?? throw new InvalidDataException("File không đúng mẫu: không thấy dòng tiêu đề có cột \"Mã\" và \"Tên\".");
            var map = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var cell in sheet.Row(headerRow).CellsUsed())
            {
                map.TryAdd(SearchText.Normalize(cell.GetString()), cell.Address.ColumnNumber);
            }

            string? Get(IXLRow row, int index)
            {
                var key = SearchText.Normalize(Columns[index].Header);
                if (!map.TryGetValue(key, out var column))
                {
                    return null;
                }

                var cell = row.Cell(column);
                var text = cell.DataType == XLDataType.Number
                    ? cell.GetDouble().ToString(CultureInfo.InvariantCulture)
                    : cell.GetString();
                return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
            }

            var rows = new List<PartnerExcelRow>();
            var last = sheet.LastRowUsed()?.RowNumber() ?? headerRow;
            for (var r = headerRow + 1; r <= last; r++)
            {
                var row = sheet.Row(r);
                var values = Enumerable.Range(0, Columns.Length).Select(i => Get(row, i)).ToArray();
                if (values.All(v => v is null) || (r == headerRow + 1 && IsHintRow(values)))
                {
                    continue;
                }

                rows.Add(new PartnerExcelRow(r, values[0], values[1], values[2], values[3], values[4], values[5], values[6], values[7], values[8],
                    values[9], values[10], values[11], values[12], values[13], values[14], values[15], values[16], values[17]));
            }

            return rows;
        }
    }

    private static bool IsHintRow(string?[] values) =>
        values.Select((v, i) => v is null || v == Columns[i].Hint).All(match => match);

    private static int? FindHeaderRow(IXLWorksheet sheet)
    {
        for (var r = 1; r <= 10; r++)
        {
            var texts = sheet.Row(r).CellsUsed().Select(c => SearchText.Normalize(c.GetString())).ToHashSet();
            if (texts.Contains("ma") && texts.Contains("ten"))
            {
                return r;
            }
        }

        return null;
    }

    private static IXLWorksheet Prepare(XLWorkbook workbook, PartnerRoleType role, string title)
    {
        var sheet = workbook.Worksheets.Add(PartnerTexts.Role(role));
        sheet.Cell(1, 1).Value = title;
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        for (var c = 0; c < Columns.Length; c++)
        {
            var cell = sheet.Cell(HeaderRow, c + 1);
            cell.Value = Columns[c].Header;
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8EEF7");
        }

        // Codes, tax codes and phone numbers are text: keep leading zeros.
        foreach (var index in new[] { 1, 5, 6, 8, 9, 10, 15 })
        {
            sheet.Column(index).Style.NumberFormat.Format = "@";
        }

        sheet.SheetView.FreezeRows(HeaderRow);
        return sheet;
    }

    private static void Fill(IXLWorksheet sheet, IReadOnlyList<PartnerExcelRow> rows)
    {
        var excelRow = HeaderRow + 1;
        foreach (var row in rows)
        {
            for (var c = 0; c < Columns.Length; c++)
            {
                sheet.Cell(excelRow, c + 1).Value = Columns[c].Get(row) ?? string.Empty;
            }

            excelRow++;
        }
    }

    private static byte[] Save(XLWorkbook workbook, IXLWorksheet sheet)
    {
        sheet.Columns(1, Columns.Length + 1).AdjustToContents(HeaderRow, HeaderRow + 200, 8, 60);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}

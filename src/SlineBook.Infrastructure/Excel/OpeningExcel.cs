using System.Globalization;
using ClosedXML.Excel;
using SlineBook.Application.Opening;
using SlineBook.Domain.Common;

namespace SlineBook.Infrastructure.Excel;

/// <summary>Opening balance workbook: row 1 title, row 3 headers, data from row 4. Columns are matched by header text.</summary>
public sealed class OpeningExcel : IOpeningExcel
{
    private const int HeaderRow = 3;

    private static readonly (string Header, string Hint)[] Columns =
    [
        ("Số hiệu TK", "Tài khoản chi tiết (TK lá), ví dụ 11211"),
        ("Mã đối tượng", "Bắt buộc với TK công nợ 131, 331, 141, 334, 138, 338"),
        ("Dư Nợ", "Chỉ nhập một trong hai"),
        ("Dư Có", "Chỉ nhập một trong hai"),
        ("Số hóa đơn", "Công nợ theo từng hóa đơn (tuỳ chọn)"),
        ("Ngày hóa đơn", "dd/MM/yyyy (tuỳ chọn)"),
    ];

    public byte[] Template()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Số dư đầu kỳ");
        sheet.Cell(1, 1).Value = "Mẫu nhập số dư đầu kỳ";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        for (var c = 0; c < Columns.Length; c++)
        {
            sheet.Cell(2, c + 1).Value = Columns[c].Hint;
            var header = sheet.Cell(HeaderRow, c + 1);
            header.Value = Columns[c].Header;
            header.Style.Font.Bold = true;
            header.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8EEF7");
        }

        sheet.Row(2).Style.Font.Italic = true;
        sheet.Row(2).Style.Font.FontColor = XLColor.Gray;
        sheet.Column(1).Style.NumberFormat.Format = "@";
        sheet.Column(2).Style.NumberFormat.Format = "@";
        sheet.Column(5).Style.NumberFormat.Format = "@";
        sheet.SheetView.FreezeRows(HeaderRow);
        sheet.Columns().AdjustToContents();
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public IReadOnlyList<OpeningExcelRow> Read(Stream workbook)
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
            var headerRow = FindHeaderRow(sheet) ?? throw new InvalidDataException("File không đúng mẫu: không thấy dòng tiêu đề có cột \"Số hiệu TK\".");
            var map = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var cell in sheet.Row(headerRow).CellsUsed())
            {
                map.TryAdd(SearchText.Normalize(cell.GetString()), cell.Address.ColumnNumber);
            }

            string? Get(IXLRow row, int index, bool amount)
            {
                if (!map.TryGetValue(SearchText.Normalize(Columns[index].Header), out var column))
                {
                    return null;
                }

                var cell = row.Cell(column);
                string text;
                if (index == 5)
                {
                    text = ReadDate(cell);
                }
                else if (cell.DataType == XLDataType.Number)
                {
                    text = cell.GetDouble().ToString("0.##", CultureInfo.InvariantCulture);
                }
                else
                {
                    text = cell.GetString().Trim();
                    if (amount)
                    {
                        // Text typed the Vietnamese way: 1.234.567,5
                        text = text.Replace(".", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal).Replace(',', '.');
                    }
                }

                return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
            }

            var rows = new List<OpeningExcelRow>();
            var last = sheet.LastRowUsed()?.RowNumber() ?? headerRow;
            for (var r = headerRow + 1; r <= last; r++)
            {
                var row = sheet.Row(r);
                var values = new[] { Get(row, 0, false), Get(row, 1, false), Get(row, 2, true), Get(row, 3, true), Get(row, 4, false), Get(row, 5, false) };
                if (values.All(v => v is null) || (r == headerRow + 1 && values[0] == Columns[0].Hint))
                {
                    continue;
                }

                rows.Add(new OpeningExcelRow(r, values[0], values[1], values[2], values[3], values[4], values[5]));
            }

            return rows;
        }
    }

    /// <summary>A date cell as yyyy-MM-dd; a text cell is read as dd/MM/yyyy. Anything else is passed on as typed so the import reports it.</summary>
    private static string ReadDate(IXLCell cell)
    {
        if (cell.DataType == XLDataType.DateTime)
        {
            return DateOnly.FromDateTime(cell.GetDateTime()).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        var text = cell.GetString().Trim();
        return DateOnly.TryParseExact(text, ["dd/MM/yyyy", "d/M/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : text;
    }

    private static int? FindHeaderRow(IXLWorksheet sheet)
    {
        for (var r = 1; r <= 10; r++)
        {
            var texts = sheet.Row(r).CellsUsed().Select(c => SearchText.Normalize(c.GetString())).ToHashSet();
            if (texts.Contains(SearchText.Normalize(Columns[0].Header)))
            {
                return r;
            }
        }

        return null;
    }
}

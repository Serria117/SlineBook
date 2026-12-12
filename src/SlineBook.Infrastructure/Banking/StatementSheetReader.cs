using System.Globalization;
using ClosedXML.Excel;
using SlineBook.Application.Banking.Statements;

namespace SlineBook.Infrastructure.Banking;

/// <summary>Reads the first sheet of a bank statement workbook into a <see cref="SheetGrid"/>.</summary>
public sealed class StatementSheetReader : IStatementSheetReader
{
    private const int MaxFileBytes = 20 * 1024 * 1024;
    private const int MaxRows = 50_000;
    private const int MaxColumns = 60;

    public SheetGrid? Read(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Length is 0 or > MaxFileBytes)
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream(content, writable: false);
            using var workbook = new XLWorkbook(stream);
            var sheet = workbook.Worksheets.First();
            var rows = new List<SheetRow>();
            foreach (var row in sheet.RowsUsed().Take(MaxRows))
            {
                var cells = new Dictionary<int, SheetCell>();
                foreach (var cell in row.CellsUsed())
                {
                    var column = cell.Address.ColumnNumber;
                    if (column <= MaxColumns && ToCell(cell.Value) is { } value)
                    {
                        cells[column] = value;
                    }
                }

                if (cells.Count > 0)
                {
                    rows.Add(new SheetRow(row.RowNumber(), cells));
                }
            }

            return new SheetGrid(sheet.Name, rows);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // ClosedXML throws many unrelated types for a damaged, encrypted or foreign file.
            return null;
        }
    }

    private static SheetCell? ToCell(XLCellValue value)
    {
        if (value.IsNumber)
        {
            var number = Math.Round((decimal)value.GetNumber(), 2);
            return new SheetCell(number.ToString(CultureInfo.InvariantCulture), number);
        }

        var text = value.IsDateTime
            ? value.GetDateTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            : value.ToString(CultureInfo.InvariantCulture).Trim();
        return text.Length == 0 ? null : new SheetCell(text);
    }
}

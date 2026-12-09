using ClosedXML.Excel;
using SlineBook.Application.Reports;

namespace SlineBook.Infrastructure.Excel;

public sealed class ReportExcel : IReportExcel
{
    private const int HeaderRow = 4;

    public byte[] Write(ReportSheet report)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(report.SheetName);

        sheet.Cell(1, 1).Value = report.Title;
        sheet.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14);
        sheet.Cell(2, 1).Value = report.Info;

        for (var c = 0; c < report.Headers.Count; c++)
        {
            sheet.Cell(HeaderRow, c + 1).Value = report.Headers[c];
        }

        var header = sheet.Range(HeaderRow, 1, HeaderRow, report.Headers.Count);
        header.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#EEF2F7"));
        header.Style.Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Center);

        var row = HeaderRow;
        foreach (var values in report.Rows)
        {
            Fill(sheet, ++row, values);
        }

        foreach (var values in report.Totals)
        {
            Fill(sheet, ++row, values);
            sheet.Row(row).Style.Font.SetBold();
        }

        var table = sheet.Range(HeaderRow, 1, row, report.Headers.Count);
        table.Style.Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorder(XLBorderStyleValues.Thin);

        // Size the columns from the table only, so the long title does not stretch the first column.
        sheet.Columns(1, report.Headers.Count).AdjustToContents(HeaderRow, row, 10, 60);
        sheet.SheetView.FreezeRows(HeaderRow);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.PaperSize = XLPaperSize.A4Paper;
        sheet.PageSetup.FitToPages(1, 0);
        sheet.PageSetup.SetRowsToRepeatAtTop(HeaderRow, HeaderRow);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void Fill(IXLWorksheet sheet, int row, object?[] values)
    {
        for (var c = 0; c < values.Length; c++)
        {
            var cell = sheet.Cell(row, c + 1);
            switch (values[c])
            {
                case decimal number:
                    cell.Value = number;
                    cell.Style.NumberFormat.Format = "#,##0";
                    break;
                case DateOnly date:
                    cell.Value = date.ToDateTime(TimeOnly.MinValue);
                    cell.Style.DateFormat.Format = "dd/MM/yyyy";
                    break;
                case string text:
                    cell.Value = text;
                    break;
            }
        }
    }
}

namespace SlineBook.Application.Reports;

/// <summary>
/// A report table to be written to a workbook, as shown on screen. Cells may be text, <see cref="decimal"/>
/// (written as a number) or <see cref="DateOnly"/> (written as a date). <paramref name="Totals"/> are printed bold.
/// </summary>
public sealed record ReportSheet(
    string SheetName,
    string Title,
    string Info,
    IReadOnlyList<string> Headers,
    IReadOnlyList<object?[]> Rows,
    IReadOnlyList<object?[]> Totals);

/// <summary>Writes report workbooks (ClosedXML, in Infrastructure).</summary>
public interface IReportExcel
{
    byte[] Write(ReportSheet report);
}

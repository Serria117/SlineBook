namespace SlineBook.Application.Banking.Statements;

/// <summary>A cell as read from a workbook. <see cref="Number"/> is set when the file stores a number, not text.</summary>
public sealed record SheetCell(string Text, decimal? Number = null);

/// <summary>A row with its 1-based row number; <see cref="Cells"/> holds the non-empty cells by 1-based column.</summary>
public sealed record SheetRow(int Number, IReadOnlyDictionary<int, SheetCell> Cells);

/// <summary>The first sheet of a statement workbook, free of any Excel library.</summary>
public sealed record SheetGrid(string SheetName, IReadOnlyList<SheetRow> Rows);

public interface IStatementSheetReader
{
    /// <summary>Null when the bytes are not a readable .xlsx workbook.</summary>
    SheetGrid? Read(byte[] content);
}

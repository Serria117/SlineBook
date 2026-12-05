namespace SlineBook.UI.Components;

/// <summary>A window of rows requested by the grid (server-side paging + sorting).</summary>
public sealed record GridRequest(int StartIndex, int Count, string? SortKey, bool SortDescending, CancellationToken CancellationToken);

/// <summary>Rows of one window plus the total number of rows matching the current filter.</summary>
public sealed record GridPage<TItem>(IReadOnlyList<TItem> Items, int TotalCount);

public enum ColumnAlign
{
    Left,
    Center,
    Right,
}

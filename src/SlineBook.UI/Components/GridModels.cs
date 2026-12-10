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

/// <summary>In-memory ordering used by <see cref="SbDataGrid{TItem}"/> when no ItemsProvider is given.</summary>
public static class GridSort
{
    /// <summary>
    /// Orders by the column whose sort key is <paramref name="sortKey"/>. A null sort key (nothing clicked yet) keeps the
    /// order of <paramref name="source"/>, so callers can pre-sort their items (e.g. accounts by number).
    /// </summary>
    public static IEnumerable<TItem> Apply<TItem>(
        IEnumerable<TItem> source,
        string? sortKey,
        bool descending,
        IEnumerable<(string? SortKey, Func<TItem, object?>? Value)> columns)
    {
        if (sortKey is null)
        {
            return source;
        }

        var column = columns.FirstOrDefault(c => c.SortKey == sortKey && c.Value is not null);
        if (column.Value is null)
        {
            return source;
        }

        return descending ? source.OrderByDescending(column.Value) : source.OrderBy(column.Value);
    }
}

/// <summary>One entry of the menu of <see cref="SbSplitButton"/>.</summary>
public sealed record SbSplitItem(string Key, string Text, bool Disabled = false);

using SlineBook.UI.Components;

namespace SlineBook.UI.Tests;

public sealed class GridSortTests
{
    private sealed record Row(string Number, string Nature);

    private static readonly Row[] Accounts =
    [
        new("111", "Dư Nợ"), new("214", "Dư Có"), new("331", "Dư Có"), new("411", "Dư Có"),
    ];

    [Fact]
    public void Without_a_sort_key_the_order_of_the_items_is_kept_even_if_a_column_has_a_value_but_no_sort_key()
    {
        // The balance-nature column of the chart of accounts has a Value and no SortKey: it must not re-sort the rows
        // (regression: the list started at 214 because rows were ordered by "Dư Có" first).
        (string?, Func<Row, object?>?)[] columns = [(null, r => r.Nature), ("number", r => r.Number)];

        GridSort.Apply(Accounts, null, false, columns).Select(r => r.Number).ShouldBe(["111", "214", "331", "411"]);
    }

    [Fact]
    public void A_clicked_column_sorts_ascending_then_descending()
    {
        (string?, Func<Row, object?>?)[] columns = [("number", r => r.Number)];

        GridSort.Apply(Accounts.Reverse(), "number", false, columns).Select(r => r.Number).ShouldBe(["111", "214", "331", "411"]);
        GridSort.Apply(Accounts, "number", true, columns).Select(r => r.Number).ShouldBe(["411", "331", "214", "111"]);
    }
}

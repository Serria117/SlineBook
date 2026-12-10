using SlineBook.Domain.Inventory;

namespace SlineBook.Domain.Tests;

public class StockCostingTests
{
    private static readonly DateOnly Day = new(2026, 1, 10);

    private static CostingMove Receipt(decimal quantity, decimal amount, int day = 0) =>
        new(Guid.NewGuid(), Day.AddDays(day), true, quantity, amount, day);

    private static CostingMove Issue(decimal quantity, int day = 0) =>
        new(Guid.NewGuid(), Day.AddDays(day), false, quantity, 0m, day);

    [Fact]
    public void Moving_average_prices_each_issue_with_the_stock_at_that_moment()
    {
        var first = Issue(5m, 1);
        var second = Issue(10m, 3);

        var costs = StockCosting.MovingAverage(10m, 1_000m, [first, Receipt(5m, 800m, 2), second]);

        costs[first.Id].ShouldBe(500m);
        costs[second.Id].ShouldBe(1_300m);
    }

    [Fact]
    public void An_issue_that_empties_the_stock_takes_the_remaining_value()
    {
        var first = Issue(1m, 1);
        var last = Issue(2m, 2);

        var costs = StockCosting.MovingAverage(3m, 100m, [first, last]);

        (costs[first.Id] + costs[last.Id]).ShouldBe(100m);
    }

    [Fact]
    public void Period_average_includes_receipts_made_after_the_issue()
    {
        var issue = Issue(5m);

        var costs = StockCosting.PeriodAverage(10m, 1_000m, [issue, Receipt(10m, 2_000m, 5)]);

        costs[issue.Id].ShouldBe(750m);
    }

    [Fact]
    public void Lowest_quantity_sees_a_later_shortage_caused_by_a_backdated_issue()
    {
        var lowest = StockCosting.LowestQuantity(10m, [Issue(8m, 5), Issue(5m, 1)], Day.AddDays(1));

        lowest.ShouldBe(-3m);
    }
}

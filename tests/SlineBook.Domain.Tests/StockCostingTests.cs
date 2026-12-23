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

    private static CostingMove Return(decimal quantity, decimal price, int day = 0) =>
        new(Guid.NewGuid(), Day.AddDays(day), false, quantity, 0m, day, ReturnValue: price);

    [Fact]
    public void A_return_that_empties_the_stock_takes_only_the_value_left()
    {
        var sold = Issue(10m, 2);
        var returned = Return(10m, 2_000m, 3);

        var costs = StockCosting.MovingAverage(0m, 0m, [Receipt(10m, 1_000m), Receipt(10m, 2_000m, 1), sold, returned]);

        costs[sold.Id].ShouldBe(1_500m);
        costs[returned.Id].ShouldBe(1_500m);
    }

    [Fact]
    public void What_remains_after_a_return_has_a_new_unit_cost()
    {
        var returned = Return(5m, 1_000m, 2);
        var sold = Issue(3m, 3);

        var costs = StockCosting.MovingAverage(0m, 0m, [Receipt(10m, 1_000m), Receipt(10m, 2_000m, 1), returned, sold]);

        costs[returned.Id].ShouldBe(1_000m);
        costs[sold.Id].ShouldBe(400m);
    }

    [Fact]
    public void Period_average_takes_returns_out_before_pricing_the_other_issues()
    {
        var sold = Issue(5m, 1);
        var returned = Return(10m, 2_000m, 3);

        var costs = StockCosting.PeriodAverage(0m, 0m, [Receipt(10m, 1_000m), sold, Receipt(10m, 2_000m, 2), returned]);

        costs[returned.Id].ShouldBe(2_000m);
        costs[sold.Id].ShouldBe(500m);
    }

    [Fact]
    public void A_return_never_leaves_stock_with_a_negative_value()
    {
        var returned = Return(4m, 800m, 1);
        var rest = Issue(6m, 2);

        var costs = StockCosting.MovingAverage(10m, 500m, [returned, rest]);

        costs[returned.Id].ShouldBe(500m);
        costs[rest.Id].ShouldBe(0m);
    }

    [Fact]
    public void Period_average_without_returns_leaves_no_rounding_remainder()
    {
        var first = Issue(1m, 1);
        var last = Issue(2m, 2);

        var costs = StockCosting.PeriodAverage(3m, 100m, [first, last]);

        costs[first.Id].ShouldBe(33m);
        costs[last.Id].ShouldBe(67m);
    }

    [Fact]
    public void Lowest_quantity_sees_a_later_shortage_caused_by_a_backdated_issue()
    {
        var lowest = StockCosting.LowestQuantity(10m, [Issue(8m, 5), Issue(5m, 1)], Day.AddDays(1));

        lowest.ShouldBe(-3m);
    }
}

using SlineBook.Domain.Common;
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

    private static CostingMove CustomerReturn(CostingMove sale, decimal quantity, int day, long sequence = 0) =>
        new(Guid.NewGuid(), Day.AddDays(day), true, quantity, 0m, sequence, SourceId: sale.Id);

    [Fact]
    public void Goods_a_customer_returns_come_back_at_the_cost_they_were_sold_at()
    {
        var sold = Issue(4m, 1);
        var returned = CustomerReturn(sold, 4m, 3);
        var later = Issue(2m, 4);

        // The average is 150 when the goods come back; they still come back at 100 each.
        var costs = StockCosting.MovingAverage(0m, 0m, [Receipt(10m, 1_000m), sold, Receipt(6m, 1_200m, 2), returned, later]);

        costs[returned.Id].ShouldBe(400m);
        costs[later.Id].ShouldBe(275m);
    }

    [Fact]
    public void Partial_returns_add_up_to_exactly_the_cost_of_the_sale()
    {
        var sold = Issue(3m, 1);
        var first = CustomerReturn(sold, 1m, 2);
        var second = CustomerReturn(sold, 1m, 3);
        var last = CustomerReturn(sold, 1m, 4);

        var costs = StockCosting.MovingAverage(0m, 0m, [Receipt(3m, 100m), sold, first, second, last]);

        costs[first.Id].ShouldBe(33m);
        costs[second.Id].ShouldBe(34m);
        costs[last.Id].ShouldBe(33m);
    }

    [Fact]
    public void Goods_returned_on_the_day_of_the_sale_are_taken_after_it()
    {
        var sold = Issue(4m) with { Sequence = 1 };
        var returned = CustomerReturn(sold, 2m, 0, 2);

        var costs = StockCosting.MovingAverage(0m, 0m, [returned, Receipt(10m, 1_000m), sold]);

        costs[sold.Id].ShouldBe(400m);
        costs[returned.Id].ShouldBe(200m);
    }

    [Fact]
    public void Goods_of_an_earlier_sale_that_come_back_can_be_sold_the_same_day()
    {
        var sold = Issue(5m) with { Sequence = 1 };
        var resold = Issue(2m, 1);
        var returned = CustomerReturn(sold, 2m, 1, 5);

        var lowest = StockCosting.LowestQuantity(0m, [Receipt(5m, 500m), sold, resold, returned], Day.AddDays(1));

        lowest.ShouldBe(0m);
    }

    [Fact]
    public void A_repriced_sale_changes_the_value_of_its_return()
    {
        var sold = Issue(4m, 1);
        var returned = CustomerReturn(sold, 2m, 2);
        CostingMove[] moves = [Receipt(10m, 1_000m), sold, returned];

        StockCosting.MovingAverage(0m, 0m, moves)[returned.Id].ShouldBe(200m);
        StockCosting.MovingAverage(0m, 0m, [.. moves, Receipt(10m, 3_000m)])[returned.Id].ShouldBe(400m);
    }

    [Fact]
    public void Period_average_is_not_changed_by_the_return_of_a_sale_of_the_period()
    {
        var sold = Issue(4m, 1);
        var returned = CustomerReturn(sold, 2m, 2);
        var later = Issue(5m, 4);

        var costs = StockCosting.PeriodAverage(0m, 0m, [Receipt(10m, 1_000m), sold, returned, Receipt(10m, 2_000m, 3), later]);

        costs[sold.Id].ShouldBe(600m);
        costs[returned.Id].ShouldBe(300m);
        costs[later.Id].ShouldBe(750m);
    }

    [Fact]
    public void Period_average_receives_the_return_of_an_earlier_sale_at_its_cost()
    {
        var sold = Issue(4m, -30) with { Amount = 400m };
        var earlierReturn = CustomerReturn(sold, 1m, -20) with { Amount = 100m };
        var returned = CustomerReturn(sold, 2m, 1);
        var later = Issue(5m, 3);

        var costs = StockCosting.PeriodAverage(7m, 700m, [returned, Receipt(1m, 500m, 2), later], [sold, earlierReturn]);

        costs[returned.Id].ShouldBe(200m);
        costs[later.Id].ShouldBe(700m);
    }

    private static CostingMove Allowance(decimal units, decimal value, int day) =>
        new(Guid.NewGuid(), Day.AddDays(day), false, 0m, 0m, day, ReturnValue: value, AllowanceQuantity: units);

    [Theory]
    [InlineData(0, 200, 240)]
    [InlineData(4, 120, 240)]
    [InlineData(10, 0, 0)]
    public void Moving_average_takes_an_allowance_off_the_units_still_on_hand(int sold, int taken, int later)
    {
        var allowance = Allowance(10m, 200m, 2);
        var issue = Issue(sold == 10 ? 0m : 3m, 3);

        var costs = StockCosting.MovingAverage(0m, 0m, [Receipt(10m, 1_000m), Issue(sold, 1), allowance, issue]);

        // What is left of the value is spread over what is left of the goods.
        costs[allowance.Id].ShouldBe(taken);
        costs[issue.Id].ShouldBe(later);
    }

    [Fact]
    public void An_allowance_never_takes_more_than_the_stock_is_worth()
    {
        var allowance = Allowance(10m, 1_500m, 1);

        StockCosting.MovingAverage(0m, 0m, [Receipt(10m, 1_000m), allowance])[allowance.Id].ShouldBe(1_000m);
        StockCosting.AllowanceCost(100m, 0m, 5m, 500m).ShouldBe(0m);
        StockCosting.AllowanceCost(100m, 5m, -1m, 500m).ShouldBe(0m);
    }

    [Fact]
    public void Period_average_spreads_an_allowance_on_goods_of_the_month_over_its_sales()
    {
        var sold = Issue(4m, 1);
        var allowance = Allowance(10m, 200m, 2);

        var costs = StockCosting.PeriodAverage(0m, 0m, [Receipt(10m, 1_000m), sold, allowance]);

        costs[allowance.Id].ShouldBe(200m);
        costs[sold.Id].ShouldBe(320m);
    }

    [Fact]
    public void Period_average_takes_only_what_is_left_of_goods_bought_earlier()
    {
        var sold = Issue(3m, 1);
        var allowance = Allowance(10m, 200m, 2);

        // 4 of the 10 were sold in an earlier month.
        var costs = StockCosting.PeriodAverage(6m, 600m, [sold, allowance]);

        costs[allowance.Id].ShouldBe(120m);
        costs[sold.Id].ShouldBe(240m);
    }

    [Fact]
    public void An_allowance_is_for_the_units_that_were_not_returned()
    {
        var returned = new CostingMove(Guid.NewGuid(), Day.AddDays(2), false, 2m, 0m, 2, ReturnValue: 200m);
        var allowance = Allowance(8m, 160m, 3);

        var costs = StockCosting.MovingAverage(0m, 0m, [Receipt(10m, 1_000m), Issue(4m, 1), returned, allowance]);

        // 4 of the 8 kept units are on hand.
        costs[allowance.Id].ShouldBe(80m);
    }

    [Fact]
    public void An_allowance_does_not_change_the_value_of_a_later_customer_return()
    {
        var sold = Issue(4m, 1);
        var returned = CustomerReturn(sold, 2m, 3);

        var costs = StockCosting.MovingAverage(0m, 0m, [Receipt(10m, 1_000m), sold, Allowance(10m, 200m, 2), returned]);

        costs[returned.Id].ShouldBe(200m);
    }

    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid C = Guid.Parse("00000000-0000-0000-0000-00000000000c");

    private static (CostingMove Issue, CostingMove Receipt) Transfer(Guid from, Guid to, decimal quantity, int day = 0, int order = 0)
    {
        var issue = new CostingMove(Guid.NewGuid(), Day.AddDays(day), false, quantity, 0m, order * 2, WarehouseId: from, IsTransfer: true);
        var receipt = new CostingMove(
            Guid.NewGuid(), Day.AddDays(day), true, quantity, 0m, (order * 2) + 1, WarehouseId: to, TransferId: issue.Id, IsTransfer: true);
        return (issue, receipt);
    }

    private static CostingMove In(Guid warehouse, CostingMove move) => move with { WarehouseId = warehouse };

    private static PeriodStock Stock(decimal quantity, decimal amount, params CostingMove[] moves) => new(quantity, amount, moves);

    [Fact]
    public void Inside_a_day_transfers_come_between_the_receipts_and_the_issues()
    {
        var issue = Issue(1m) with { Sequence = 1 };
        var (moved, arrived) = Transfer(A, B, 1m, order: 2);
        var receipt = Receipt(1m, 1m) with { Sequence = 9 };

        StockCosting.InOrder([issue, arrived, receipt, moved]).Select(m => m.Id)
            .ShouldBe([receipt.Id, moved.Id, arrived.Id, issue.Id]);
    }

    [Fact]
    public void Moving_average_carries_the_cost_of_a_transfer_to_the_other_warehouse()
    {
        var (moved, arrived) = Transfer(A, B, 5m);
        var issue = In(B, Issue(3m, 1));

        var costs = StockCosting.MovingAverage(
            new Dictionary<Guid, (decimal, decimal)> { [A] = (10m, 1_000_000m), [B] = (10m, 2_000_000m) }, [issue, arrived, moved]);

        // 5 of A's 10 units worth 1.000.000; B then has 15 units worth 2.500.000, and 3 of them are worth 500.000.
        costs[moved.Id].ShouldBe(500_000m);
        costs[arrived.Id].ShouldBe(500_000m);
        costs[issue.Id].ShouldBe(500_000m);
    }

    [Fact]
    public void Goods_can_be_moved_on_through_a_chain_of_warehouses_on_one_day()
    {
        var (first, atB) = Transfer(A, B, 4m, order: 1);
        var (second, atC) = Transfer(B, C, 2m, order: 2);

        var costs = StockCosting.MovingAverage(
            new Dictionary<Guid, (decimal, decimal)> { [A] = (10m, 1_000_000m) }, [second, atC, first, atB]);

        // 4 units at 100.000 go to B, 2 of them on to C.
        costs[atB.Id].ShouldBe(400_000m);
        costs[atC.Id].ShouldBe(200_000m);
    }

    [Fact]
    public void A_transfer_receipt_keeps_its_amount_when_its_issue_is_not_loaded()
    {
        var (_, arrived) = Transfer(A, B, 5m);
        var issue = In(B, Issue(5m, 1));

        var costs = StockCosting.MovingAverage(0m, 0m, [arrived with { Amount = 300_000m }, issue]);

        costs[arrived.Id].ShouldBe(300_000m);
        costs[issue.Id].ShouldBe(300_000m);
    }

    [Fact]
    public void Period_average_prices_the_source_warehouse_first()
    {
        var (moved, arrived) = Transfer(A, B, 5m, 1);
        var issue = In(B, Issue(10m, 2));
        var later = In(A, Receipt(10m, 2_000_000m, 5));

        var costs = StockCosting.PeriodAverage(new Dictionary<Guid, PeriodStock>
        {
            [B] = Stock(5m, 1_000_000m, arrived, issue),
            [A] = Stock(10m, 1_000_000m, moved, later),
        });

        // A: 20 units worth 3.000.000, so 150.000 a unit. B: 10 units worth 1.000.000 + 750.000, all issued.
        costs[moved.Id].ShouldBe(750_000m);
        costs[arrived.Id].ShouldBe(750_000m);
        costs[issue.Id].ShouldBe(1_750_000m);
    }

    [Fact]
    public void Period_average_solves_warehouses_that_send_goods_to_each_other_together()
    {
        var (toB, atB) = Transfer(A, B, 5m, 1);
        var (toA, atA) = Transfer(B, A, 5m, 2);

        var costs = StockCosting.PeriodAverage(new Dictionary<Guid, PeriodStock>
        {
            [A] = Stock(10m, 1_000_000m, toB, atA),
            [B] = Stock(0m, 0m, In(B, Receipt(10m, 2_000_000m)), atB, toA),
        });

        // 15a - 5b = 1.000.000 and 15b - 5a = 2.000.000 give a = 125.000 and b = 175.000 a unit.
        costs[toB.Id].ShouldBe(625_000m);
        costs[atB.Id].ShouldBe(625_000m);
        costs[toA.Id].ShouldBe(875_000m);
        costs[atA.Id].ShouldBe(875_000m);
    }

    [Fact]
    public void Period_average_keeps_the_total_value_when_a_warehouse_in_a_circle_is_emptied()
    {
        var (toB, atB) = Transfer(A, B, 3m, 1);
        var (toA, atA) = Transfer(B, A, 2m, 2);
        var issue = In(A, Issue(2m, 3));

        var costs = StockCosting.PeriodAverage(new Dictionary<Guid, PeriodStock>
        {
            [A] = Stock(3m, 100_000m, toB, atA, issue),
            [B] = Stock(0m, 0m, In(B, Receipt(4m, 50_000m)), atB, toA),
        });

        // 5a - 2b = 100.000 and 7b - 3a = 50.000 give b = 550.000 / 29 and a = 27.586,2..., so the transfers are
        // 3a = 82.759 and 2b = 37.931. A then issues the rest of its 137.931: 137.931 - 82.759 = 55.172.
        costs[toB.Id].ShouldBe(82_759m);
        costs[atB.Id].ShouldBe(82_759m);
        costs[toA.Id].ShouldBe(37_931m);
        costs[atA.Id].ShouldBe(37_931m);
        costs[issue.Id].ShouldBe(55_172m);

        // A is empty and worth nothing; B keeps 5 units worth 150.000 - 55.172 = 94.828.
        (100_000m + costs[atA.Id] - costs[toB.Id] - costs[issue.Id]).ShouldBe(0m);
        (50_000m + costs[atB.Id] - costs[toA.Id]).ShouldBe(94_828m);
    }

    [Fact]
    public void Period_average_solves_a_circle_of_three_warehouses()
    {
        var (toB, atB) = Transfer(A, B, 5m, 1);
        var (toC, atC) = Transfer(B, C, 5m, 2);
        var (toA, atA) = Transfer(C, A, 5m, 3);

        var costs = StockCosting.PeriodAverage(new Dictionary<Guid, PeriodStock>
        {
            [A] = Stock(10m, 1_000_000m, toB, atA),
            [B] = Stock(0m, 0m, In(B, Receipt(10m, 2_000_000m)), atB, toC),
            [C] = Stock(0m, 0m, In(C, Receipt(10m, 3_000_000m)), atC, toA),
        });

        // 3a - c = 200.000, 3b - a = 400.000 and 3c - b = 600.000 give c = 6.800.000 / 26, a = (200.000 + c) / 3 and
        // b = (400.000 + a) / 3; each transfer is 5 units.
        costs[toB.Id].ShouldBe(769_231m);
        costs[toC.Id].ShouldBe(923_077m);
        costs[toA.Id].ShouldBe(1_307_692m);
        costs[atB.Id].ShouldBe(costs[toB.Id]);
        costs[atC.Id].ShouldBe(costs[toC.Id]);
        costs[atA.Id].ShouldBe(costs[toA.Id]);
    }

    [Fact]
    public void Only_a_receipt_can_belong_to_the_issue_of_a_transfer()
    {
        var id = Guid.NewGuid();
        Should.Throw<DomainException>(() => StockMovement.Create(id, id, Day, id, id, id, false, 1m, 0m, 1, transferMovementId: id))
            .Code.ShouldBe("stock.movement_invalid");

        var receipt = StockMovement.Create(id, id, Day, id, id, id, true, 1m, 0m, 1, transferMovementId: id);
        receipt.SetCost(5m, false);
        receipt.Amount.ShouldBe(5m);
    }
}

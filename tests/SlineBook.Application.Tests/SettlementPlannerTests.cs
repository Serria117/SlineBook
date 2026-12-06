using SlineBook.Application.Settlements;

namespace SlineBook.Application.Tests;

public class SettlementPlannerTests
{
    private static OpenItem Item(DateOnly date, decimal remaining, int seq = 1) => new(Guid.NewGuid(), date, seq, remaining);

    [Fact]
    public void Fifo_pays_the_oldest_debts_with_the_oldest_payments()
    {
        var old = Item(new DateOnly(2026, 1, 1), 100m);
        var recent = Item(new DateOnly(2026, 2, 1), 100m);
        var payment = Item(new DateOnly(2026, 3, 1), 150m);

        var plan = SettlementPlanner.Fifo([recent, old], [payment]);

        plan.Count.ShouldBe(2);
        plan[0].IncreaseEntryId.ShouldBe(old.EntryId);
        plan[0].Amount.ShouldBe(100m);
        plan[1].IncreaseEntryId.ShouldBe(recent.EntryId);
        plan[1].Amount.ShouldBe(50m);
    }

    [Fact]
    public void One_debt_can_use_several_payments()
    {
        var debt = Item(new DateOnly(2026, 1, 1), 100m);
        var first = Item(new DateOnly(2026, 1, 5), 30m);
        var second = Item(new DateOnly(2026, 1, 9), 100m);

        var plan = SettlementPlanner.Fifo([debt], [second, first]);

        plan.Select(p => p.DecreaseEntryId).ShouldBe([first.EntryId, second.EntryId]);
        plan.Sum(p => p.Amount).ShouldBe(100m);
    }

    [Fact]
    public void Match_cuts_wanted_amounts_to_what_payments_cover()
    {
        var debt = Item(new DateOnly(2026, 1, 1), 500m);
        var payment = Item(new DateOnly(2026, 1, 2), 80m);

        var plan = SettlementPlanner.Match([(debt.EntryId, 500m)], [payment]);

        plan.Sum(p => p.Amount).ShouldBe(80m);
    }
}

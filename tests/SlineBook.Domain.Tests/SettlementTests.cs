using SlineBook.Domain.Common;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Domain.Tests;

public class SettlementTests
{
    private static readonly DateOnly Day = new(2026, 12, 6);

    [Fact]
    public void A_settlement_keeps_its_values()
    {
        var partner = Guid.NewGuid();
        var account = Guid.NewGuid();
        var increase = Guid.NewGuid();
        var decrease = Guid.NewGuid();

        var settlement = Settlement.Create(partner, account, increase, decrease, 100m, Day, SettlementKind.Manual);

        settlement.PartnerId.ShouldBe(partner);
        settlement.IncreaseEntryId.ShouldBe(increase);
        settlement.DecreaseEntryId.ShouldBe(decrease);
        settlement.Amount.ShouldBe(100m);
    }

    [Fact]
    public void Amount_must_be_positive_and_the_two_entries_must_differ()
    {
        var entry = Guid.NewGuid();

        Should.Throw<DomainException>(() => Settlement.Create(Guid.NewGuid(), Guid.NewGuid(), entry, Guid.NewGuid(), 0m, Day, SettlementKind.Manual))
            .Code.ShouldBe("settlement.amount_invalid");
        Should.Throw<DomainException>(() => Settlement.Create(Guid.NewGuid(), Guid.NewGuid(), entry, entry, 10m, Day, SettlementKind.Manual))
            .Code.ShouldBe("settlement.same_entry");
    }
}

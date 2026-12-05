using SlineBook.Domain.Common;
using SlineBook.Domain.Policies;

namespace SlineBook.Domain.Tests;

public class PolicyRulesTests
{
    private static readonly DateOnly Start = new(2026, 1, 1);

    [Fact]
    public void Consistency_bound_policy_can_only_change_on_a_fiscal_year_start()
    {
        PolicyRules.ValidateEffectiveDate(PolicyKind.InventoryCosting, new DateOnly(2027, 1, 1), Start, 1, null).ShouldBeNull();
        PolicyRules.ValidateEffectiveDate(PolicyKind.InventoryCosting, new DateOnly(2027, 4, 1), Start, 4, null).ShouldBeNull();
        PolicyRules.ValidateEffectiveDate(PolicyKind.InventoryCosting, new DateOnly(2026, 7, 1), Start, 1, null).ShouldNotBeNull();
        PolicyRules.ValidateEffectiveDate(PolicyKind.VatMethod, new DateOnly(2026, 7, 1), Start, 1, null).ShouldNotBeNull();
    }

    [Fact]
    public void Other_policies_may_change_any_day_after_the_lock_date()
    {
        PolicyRules.ValidateEffectiveDate(PolicyKind.DepreciationDefault, new DateOnly(2026, 7, 15), Start, 1, null).ShouldBeNull();
        PolicyRules.ValidateEffectiveDate(PolicyKind.DepreciationDefault, new DateOnly(2026, 3, 31), Start, 1, new DateOnly(2026, 3, 31)).ShouldNotBeNull();
        PolicyRules.ValidateEffectiveDate(PolicyKind.DepreciationDefault, new DateOnly(2025, 12, 31), Start, 1, null).ShouldNotBeNull();
    }

    [Fact]
    public void Value_on_a_date_is_the_latest_effective_entry()
    {
        var history = new[]
        {
            new AccountingPolicy(PolicyKind.InventoryCosting, nameof(InventoryCostingMethod.PeriodAverage), Start),
            new AccountingPolicy(PolicyKind.InventoryCosting, nameof(InventoryCostingMethod.Fifo), new DateOnly(2027, 1, 1)),
        };

        PolicyRules.ValueOn(history, PolicyKind.InventoryCosting, new DateOnly(2026, 12, 31)).ShouldBe("PeriodAverage");
        PolicyRules.ValueOn(history, PolicyKind.InventoryCosting, new DateOnly(2027, 1, 1)).ShouldBe("Fifo");
        PolicyRules.ValueOn(history, PolicyKind.InventoryCosting, new DateOnly(2025, 1, 1)).ShouldBeNull();
        PolicyRules.ValueOn(history, PolicyKind.VatMethod, new DateOnly(2027, 1, 1)).ShouldBeNull();
    }

    [Theory]
    [InlineData(PolicyKind.InventoryCosting, "Fifo", true)]
    [InlineData(PolicyKind.InventoryCosting, "Lifo", false)]
    [InlineData(PolicyKind.InventoryCosting, "3", false)]
    [InlineData(PolicyKind.VatMethod, "DirectOnRevenue", true)]
    [InlineData(PolicyKind.VatMethod, "fifo", false)]
    public void Policy_values_are_enum_member_names(PolicyKind kind, string value, bool valid)
    {
        PolicyCatalog.IsValidValue(kind, value).ShouldBe(valid);
    }

    [Fact]
    public void Initial_policies_cover_every_kind_with_valid_values()
    {
        var values = new InitialPolicies().Values().ToList();

        values.Select(v => v.Kind).ShouldBe(Enum.GetValues<PolicyKind>(), ignoreOrder: true);
        values.ShouldAllBe(v => PolicyCatalog.IsValidValue(v.Kind, v.Value));
    }

    [Fact]
    public void Periodic_inventory_is_refused_for_TT99_only()
    {
        PolicyRules.IsInventorySystemAllowed("TT99", InventorySystem.Periodic).ShouldBeFalse();
        PolicyRules.IsInventorySystemAllowed("TT200", InventorySystem.Periodic).ShouldBeTrue();
        PolicyRules.IsInventorySystemAllowed("TT99", InventorySystem.Perpetual).ShouldBeTrue();
    }

    [Fact]
    public void At_least_one_sector_is_required()
    {
        PolicyRules.IsValidSectorSet(BusinessSector.None).ShouldBeFalse();
        PolicyRules.IsValidSectorSet(BusinessSector.Trade | BusinessSector.Construction).ShouldBeTrue();
        Should.Throw<DomainException>(() => BusinessProfile.Create(BusinessSector.None));
    }

    [Fact]
    public void Costing_policies_apply_to_manufacturing_and_construction()
    {
        PolicyCatalog.AppliesTo(PolicyKind.CostingMethod, BusinessSector.Trade | BusinessSector.Service).ShouldBeFalse();
        PolicyCatalog.AppliesTo(PolicyKind.CostingMethod, BusinessSector.Construction).ShouldBeTrue();
        PolicyCatalog.AppliesTo(PolicyKind.VatMethod, BusinessSector.Service).ShouldBeTrue();
    }

    [Fact]
    public void Vat_direct_rate_validates_rate_and_dates()
    {
        var rate = new VatDirectRate("pp", "Phân phối hàng hóa", 1m, Start);
        rate.Code.ShouldBe("PP");
        rate.AppliesOn(Start).ShouldBeTrue();
        rate.AppliesOn(Start.AddDays(-1)).ShouldBeFalse();

        Should.Throw<DomainException>(() => new VatDirectRate("X", "Nhóm", 100.5m, Start));
        Should.Throw<DomainException>(() => new VatDirectRate("X", "Nhóm", 1.234m, Start));
        Should.Throw<DomainException>(() => new VatDirectRate("X", "Nhóm", 1m, Start, Start.AddDays(-1)));
    }
}

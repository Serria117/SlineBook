using SlineBook.Domain.Vouchers;
using SlineBook.Regimes.Catalog;
using SlineBook.Regimes.Format;

namespace SlineBook.Application.Tests;

/// <summary>The owner-approved posting role map must cover every role and point at real regime accounts.</summary>
public class PostingRoleMapTests
{
    private static readonly PostingRoleMap Map = PostingRoleMap.LoadBuiltIn();

    [Fact]
    public void Every_role_has_a_regime_account_in_every_package()
    {
        Map.Validate(new BuiltInRegimeCatalog().Packages).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("TT133", PostingRole.Cash, "1111")]
    [InlineData("TT99", PostingRole.Cash, "111")]
    [InlineData("TT200", PostingRole.GoodsInventory, "1561")]
    [InlineData("TT133", PostingRole.RevenueDiscount, "511")]
    [InlineData("TT200", PostingRole.RevenueReturns, "5212")]
    [InlineData("TT99", PostingRole.RevenueAllowance, "521")]
    [InlineData("TT133", PostingRole.SellingExpense, "6421")]
    [InlineData("TT200", PostingRole.BankFee, "6428")]
    [InlineData("TT99", PostingRole.BankFee, "642")]
    [InlineData("TT99", PostingRole.VatOutput, "33311")]
    public void Approved_defaults(string regime, PostingRole role, string number)
    {
        Map.DefaultAccount(regime, role).ShouldBe(number);
    }

    [Fact]
    public void Unknown_roles_and_duplicates_are_rejected()
    {
        Should.Throw<InvalidDataException>(() => PostingRoleMap.Deserialize(
            """{ "format": 1, "version": "x", "roles": [ { "role": "Nope", "accounts": { "TT99": "111" } } ] }"""));
        Should.Throw<InvalidDataException>(() => PostingRoleMap.Deserialize(
            """{ "format": 1, "version": "x", "roles": [ { "role": "Cash", "accounts": {} }, { "role": "Cash", "accounts": {} } ] }"""));
    }

    [Fact]
    public void Validation_reports_a_missing_role()
    {
        var map = PostingRoleMap.Deserialize("""{ "format": 1, "version": "x", "roles": [ { "role": "Cash", "accounts": { "TT99": "111" } } ] }""");

        map.Validate(new BuiltInRegimeCatalog().Packages).ShouldContain("role Bank: no entry");
    }
}

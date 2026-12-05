using SlineBook.Domain.Accounts;
using SlineBook.Domain.Common;

namespace SlineBook.Domain.Tests;

public class AccountTests
{
    private static Account Cash() =>
        Account.FromRegime("111", "Tiền mặt", 1, null, BalanceNature.Debit, AccountCategory.Asset, AccountOrigin.Regime);

    [Fact]
    public void Detail_account_inherits_level_nature_and_category_from_parent()
    {
        var detail = Account.CreateDetail(Cash(), "11121", "Tiền mặt USD");

        detail.Level.ShouldBe(2);
        detail.BalanceNature.ShouldBe(BalanceNature.Debit);
        detail.Category.ShouldBe(AccountCategory.Asset);
        detail.Origin.ShouldBe(AccountOrigin.User);
        detail.IsActive.ShouldBeTrue();
    }

    [Theory]
    [InlineData("112")]
    [InlineData("111")]
    [InlineData("11A1")]
    [InlineData("")]
    public void Detail_number_must_extend_the_parent_number_with_digits(string number)
    {
        Should.Throw<DomainException>(() => Account.CreateDetail(Cash(), number, "Chi tiết"));
    }

    [Fact]
    public void Cannot_add_detail_under_inactive_account()
    {
        var parent = Cash();
        parent.Deactivate();

        Should.Throw<DomainException>(() => Account.CreateDetail(parent, "1118", "Chi tiết")).Code.ShouldBe("account.parent_inactive");
    }

    [Fact]
    public void Regime_accounts_cannot_be_renamed_by_users()
    {
        Should.Throw<DomainException>(() => Cash().Rename("Khác")).Code.ShouldBe("account.regime_readonly");
    }

    [Fact]
    public void User_accounts_can_be_renamed_and_names_are_required()
    {
        var detail = Account.CreateDetail(Cash(), "1118", "Tạm");
        detail.Rename("  Quỹ chi nhánh  ");

        detail.Name.ShouldBe("Quỹ chi nhánh");
        Should.Throw<DomainException>(() => detail.Rename(" "));
    }
}

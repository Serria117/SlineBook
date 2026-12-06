using SlineBook.Domain.Accounts;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Domain.Tests;

public class PostingRoleResolverTests
{
    private static readonly DateOnly Day = new(2026, 12, 6);

    private static Account Regime(string number, Account? parent = null) =>
        Account.FromRegime(number, "TK " + number, parent is null ? 1 : parent.Level + 1, parent, BalanceNature.Debit, AccountCategory.Asset, AccountOrigin.Regime);

    [Fact]
    public void A_leaf_default_account_is_resolved()
    {
        var bank = Regime("112");

        var result = PostingRoleResolver.Resolve(PostingRole.Bank, Day, [bank], [], "112");

        result.Outcome.ShouldBe(PostingRoleOutcome.Resolved);
        result.AccountId.ShouldBe(bank.Id);
    }

    [Fact]
    public void A_default_account_with_detail_accounts_needs_a_detail_choice()
    {
        var bank = Regime("1121");
        var vcb = Account.CreateDetail(bank, "11211", "VCB 001");
        var tcb = Account.CreateDetail(bank, "11212", "TCB 002");

        var result = PostingRoleResolver.Resolve(PostingRole.Bank, Day, [bank, vcb, tcb], [], "1121");

        result.Outcome.ShouldBe(PostingRoleOutcome.NeedsDetail);
        result.ParentAccountId.ShouldBe(bank.Id);
        result.Candidates!.ShouldBe([vcb.Id, tcb.Id]);
    }

    [Fact]
    public void Inactive_detail_accounts_do_not_count_and_the_parent_is_postable_again()
    {
        var bank = Regime("1121");
        var vcb = Account.CreateDetail(bank, "11211", "VCB 001");
        PostingRoleResolver.IsPostable(bank, [bank, vcb]).ShouldBeFalse();

        vcb.Deactivate();

        PostingRoleResolver.IsPostable(bank, [bank, vcb]).ShouldBeTrue();
        PostingRoleResolver.Resolve(PostingRole.Bank, Day, [bank, vcb], [], "1121").AccountId.ShouldBe(bank.Id);
    }

    [Fact]
    public void Candidates_include_deeper_leaves_but_not_intermediate_accounts()
    {
        var bank = Regime("1121");
        var vcb = Account.CreateDetail(bank, "11211", "VCB");
        var vcbHn = Account.CreateDetail(vcb, "112111", "VCB Hà Nội");

        PostingRoleResolver.LeafDescendants(bank, [bank, vcb, vcbHn]).Select(a => a.Number).ShouldBe(["112111"]);
    }

    [Fact]
    public void The_latest_override_effective_on_the_date_wins()
    {
        var bank = Regime("1121");
        var vcb = Account.CreateDetail(bank, "11211", "VCB");
        var tcb = Account.CreateDetail(bank, "11212", "TCB");
        PostingRoleOverride[] overrides =
        [
            new(PostingRole.Bank, vcb.Id, new DateOnly(2026, 1, 1)),
            new(PostingRole.Bank, tcb.Id, new DateOnly(2026, 12, 1)),
        ];
        Account[] accounts = [bank, vcb, tcb];

        PostingRoleResolver.Resolve(PostingRole.Bank, new DateOnly(2026, 6, 1), accounts, overrides, "1121").AccountId.ShouldBe(vcb.Id);
        PostingRoleResolver.Resolve(PostingRole.Bank, Day, accounts, overrides, "1121").AccountId.ShouldBe(tcb.Id);
        PostingRoleResolver.Resolve(PostingRole.Bank, new DateOnly(2025, 12, 31), accounts, overrides, "1121").Outcome.ShouldBe(PostingRoleOutcome.NeedsDetail);
    }

    [Fact]
    public void An_override_for_another_role_is_ignored()
    {
        var cash = Regime("111");
        var other = Regime("112");

        var result = PostingRoleResolver.Resolve(PostingRole.Cash, Day, [cash, other], [new(PostingRole.Bank, other.Id, Day)], "111");

        result.AccountId.ShouldBe(cash.Id);
    }

    [Fact]
    public void Missing_inactive_or_unmapped_accounts_are_not_found()
    {
        var cash = Regime("111");

        PostingRoleResolver.Resolve(PostingRole.Cash, Day, [cash], [], "999").Outcome.ShouldBe(PostingRoleOutcome.NotFound);
        PostingRoleResolver.Resolve(PostingRole.Cash, Day, [cash], [], null).Outcome.ShouldBe(PostingRoleOutcome.NotFound);

        cash.Deactivate();
        PostingRoleResolver.Resolve(PostingRole.Cash, Day, [cash], [], "111").Outcome.ShouldBe(PostingRoleOutcome.NotFound);
    }
}

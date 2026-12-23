using SlineBook.Domain.Vouchers;

namespace SlineBook.Domain.Tests;

public class AccountRulesTests
{
    [Theory]
    [InlineData(AccountRuleKind.PurchaseGoods, "156", true)]
    [InlineData(AccountRuleKind.PurchaseGoods, "642", false)]
    [InlineData(AccountRuleKind.PurchaseFixedAsset, "2111", true)]
    [InlineData(AccountRuleKind.PurchaseServices, "6422", true)]
    [InlineData(AccountRuleKind.PurchaseServices, "156", false)]
    [InlineData(AccountRuleKind.SalesGoods, "5111", true)]
    [InlineData(AccountRuleKind.SalesGoods, "5113", false)]
    [InlineData(AccountRuleKind.SalesServices, "5113", true)]
    [InlineData(AccountRuleKind.CashReceipt, "131", true)]
    [InlineData(AccountRuleKind.CashReceipt, "5111", false)]
    [InlineData(AccountRuleKind.BankCredit, "511", false)]
    [InlineData(AccountRuleKind.CashPayment, "1331", true)]
    [InlineData(AccountRuleKind.CashPayment, "156", false)]
    [InlineData(AccountRuleKind.BankDebit, "2111", false)]
    [InlineData(AccountRuleKind.BankDebit, "33311", true)]
    public void Default_lists_follow_the_owner_decisions(AccountRuleKind kind, string account, bool allowed) =>
        AccountRules.Default.Allows(kind, account).ShouldBe(allowed);

    [Theory]
    [InlineData("2111", true)]
    [InlineData("2411", true)]
    [InlineData("156", false)]
    [InlineData("6422", false)]
    public void A_fixed_asset_purchase_is_told_by_its_accounts(string account, bool expected) =>
        AccountRules.Default.IsFixedAssetPurchase([account]).ShouldBe(expected);

    [Fact]
    public void Receipts_and_bank_credits_share_defaults_as_do_payments_and_bank_debits()
    {
        AccountRules.DefaultPrefixes(AccountRuleKind.BankCredit).ShouldBe(AccountRules.DefaultPrefixes(AccountRuleKind.CashReceipt));
        AccountRules.DefaultPrefixes(AccountRuleKind.BankDebit).ShouldBe(AccountRules.DefaultPrefixes(AccountRuleKind.CashPayment));
    }

    [Fact]
    public void An_edited_list_replaces_only_its_own_default()
    {
        var rules = new AccountRules(new Dictionary<AccountRuleKind, IReadOnlyList<string>>
        {
            [AccountRuleKind.CashReceipt] = ["711"],
        });

        rules.IsCustomized(AccountRuleKind.CashReceipt).ShouldBeTrue();
        rules.Allows(AccountRuleKind.CashReceipt, "131").ShouldBeFalse();
        rules.Allows(AccountRuleKind.CashReceipt, "711").ShouldBeTrue();
        rules.IsCustomized(AccountRuleKind.BankCredit).ShouldBeFalse();
        rules.Allows(AccountRuleKind.BankCredit, "131").ShouldBeTrue();
    }

    [Fact]
    public void The_single_revenue_account_of_TT99_is_allowed_for_sales_whatever_the_list_says()
    {
        var rules = new AccountRules(new Dictionary<AccountRuleKind, IReadOnlyList<string>>
        {
            [AccountRuleKind.SalesGoods] = ["5111"],
        });

        rules.Allows(AccountRuleKind.SalesGoods, "511").ShouldBeTrue();
        rules.Allows(AccountRuleKind.SalesServices, "511").ShouldBeTrue();
        rules.Allows(AccountRuleKind.CashReceipt, "511").ShouldBeFalse();
    }

    [Theory]
    [InlineData("131", true)]
    [InlineData("3338", true)]
    [InlineData("1234567890", true)]
    [InlineData("13", false)]
    [InlineData("12345678901", false)]
    [InlineData("13a", false)]
    [InlineData("", false)]
    public void A_prefix_is_three_to_ten_digits(string prefix, bool valid) =>
        AccountRules.IsValidPrefix(prefix).ShouldBe(valid);

    [Fact]
    public void Only_receipts_payments_and_bank_vouchers_have_a_counter_account_list()
    {
        AccountRules.ForMoneyVoucher(VoucherType.CashReceipt).ShouldBe(AccountRuleKind.CashReceipt);
        AccountRules.ForMoneyVoucher(VoucherType.CashPayment).ShouldBe(AccountRuleKind.CashPayment);
        AccountRules.ForMoneyVoucher(VoucherType.BankCredit).ShouldBe(AccountRuleKind.BankCredit);
        AccountRules.ForMoneyVoucher(VoucherType.BankDebit).ShouldBe(AccountRuleKind.BankDebit);
        AccountRules.ForMoneyVoucher(VoucherType.General).ShouldBeNull();
        AccountRules.ForMoneyVoucher(VoucherType.SalesInvoice).ShouldBeNull();
    }
}

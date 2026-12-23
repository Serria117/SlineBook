using SlineBook.Application.Vouchers;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Banking;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Application.Tests;

public class VoucherPostingCheckerTests
{
    private static readonly DateOnly Day = new(2026, 12, 6);

    private static Account Regime(string number, Account? parent = null) =>
        Account.FromRegime(number, "TK " + number, parent is null ? 1 : parent.Level + 1, parent, BalanceNature.Debit, AccountCategory.Asset, AccountOrigin.Regime);

    private static VoucherCheckContext Context(
        IEnumerable<Account> accounts,
        IEnumerable<BankAccount>? banks = null,
        IEnumerable<PartnerState>? partners = null,
        DateOnly? lockDate = null) =>
        new(accounts.ToList(), (banks ?? []).ToList(), (partners ?? []).ToDictionary(p => p.Id), lockDate);

    private static Voucher General(VoucherType type, params VoucherLineInput[] lines)
    {
        var voucher = Voucher.Create(type, "NK00001", new VoucherHeader(Day, Day));
        voucher.ReplaceLines(lines);
        return voucher;
    }

    private static string[] Codes(VoucherCheck check) => check.Errors.Select(e => e.Code).ToArray();

    [Fact]
    public void A_balanced_voucher_on_leaf_accounts_can_be_posted()
    {
        var cash = Regime("111");
        var revenue = Regime("711");
        var voucher = General(VoucherType.General, new VoucherLineInput(cash.Id, revenue.Id, 100m));

        var check = VoucherPostingChecker.Check(voucher, Context([cash, revenue]));

        check.CanPost.ShouldBeTrue();
        check.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_lock_date_blocks_posting_on_or_before_it()
    {
        var cash = Regime("111");
        var revenue = Regime("711");
        var voucher = General(VoucherType.General, new VoucherLineInput(cash.Id, revenue.Id, 100m));

        Codes(VoucherPostingChecker.Check(voucher, Context([cash, revenue], lockDate: Day))).ShouldContain("voucher.period_locked");
        VoucherPostingChecker.Check(voucher, Context([cash, revenue], lockDate: Day.AddDays(-1))).CanPost.ShouldBeTrue();
    }

    [Fact]
    public void Accounts_must_exist_be_active_and_be_leaf_accounts()
    {
        var bank = Regime("1121");
        var detail = Account.CreateDetail(bank, "11211", "VCB");
        var revenue = Regime("711");
        var inactive = Regime("811");
        inactive.Deactivate();
        var missing = Guid.CreateVersion7();

        Codes(VoucherPostingChecker.Check(
            General(VoucherType.General, new VoucherLineInput(bank.Id, revenue.Id, 1m)), Context([bank, detail, revenue])))
            .ShouldContain("voucher.account_not_postable");
        Codes(VoucherPostingChecker.Check(
            General(VoucherType.General, new VoucherLineInput(inactive.Id, revenue.Id, 1m)), Context([inactive, revenue])))
            .ShouldContain("voucher.account_inactive");
        Codes(VoucherPostingChecker.Check(
            General(VoucherType.General, new VoucherLineInput(missing, revenue.Id, 1m)), Context([revenue])))
            .ShouldContain("voucher.account_missing");
    }

    [Theory]
    [InlineData("1381", "3381", false)]
    [InlineData("1388", "3388", true)]
    public void A_count_difference_on_a_stock_voucher_needs_no_partner(string shortage, string surplus, bool partnerNeeded)
    {
        var goods = Regime("156");
        var missing = Regime(shortage);
        var extra = Regime(surplus);
        var context = Context([goods, missing, extra]);

        string[] Post(VoucherType type, VoucherLineInput line) => Codes(VoucherPostingChecker.Check(General(type, line), context));

        Post(VoucherType.StockReceipt, new VoucherLineInput(goods.Id, extra.Id, 50m)).Contains("voucher.partner_required").ShouldBe(partnerNeeded);
        Post(VoucherType.StockIssue, new VoucherLineInput(missing.Id, goods.Id, 0m, Kind: VoucherLineKind.StockIssue))
            .Contains("voucher.partner_required").ShouldBe(partnerNeeded);
        Post(VoucherType.General, new VoucherLineInput(goods.Id, extra.Id, 50m)).ShouldContain("voucher.partner_required");
    }

    [Fact]
    public void A_debt_account_needs_an_active_partner()
    {
        var cash = Regime("111");
        var receivable = Regime("131");
        var partner = new PartnerState(Guid.CreateVersion7(), "KH00001", true);

        Codes(VoucherPostingChecker.Check(
            General(VoucherType.CashReceipt, new VoucherLineInput(cash.Id, receivable.Id, 50m)), Context([cash, receivable])))
            .ShouldContain("voucher.partner_required");
        VoucherPostingChecker.Check(
            General(VoucherType.CashReceipt, new VoucherLineInput(cash.Id, receivable.Id, 50m, PartnerId: partner.Id)), Context([cash, receivable], partners: [partner]))
            .CanPost.ShouldBeTrue();
        Codes(VoucherPostingChecker.Check(
            General(VoucherType.CashReceipt, new VoucherLineInput(cash.Id, receivable.Id, 50m, PartnerId: partner.Id)),
            Context([cash, receivable], partners: [partner with { IsActive = false }])))
            .ShouldContain("voucher.partner_inactive");
    }

    [Fact]
    public void Bank_vouchers_must_use_the_ledger_account_of_their_bank_account()
    {
        var parent = Regime("1121");
        var vcb = Account.CreateDetail(parent, "11211", "VCB");
        var tcb = Account.CreateDetail(parent, "11212", "TCB");
        var revenue = Regime("711");
        var vcbBank = BankAccount.Create("VCB", vcb.Id, new BankAccountInfo("001", null, null, null, null));
        var tcbBank = BankAccount.Create("TCB", tcb.Id, new BankAccountInfo("002", null, null, null, null));
        var accounts = new[] { parent, vcb, tcb, revenue };
        var header = new VoucherHeader(Day, Day, BankAccountId: vcbBank.Id);

        Voucher Credit(Guid debit)
        {
            var voucher = Voucher.Create(VoucherType.BankCredit, "BC00001", header);
            voucher.ReplaceLines(VoucherPostingChecker.ApplyBankBinding([new VoucherLineInput(debit, revenue.Id, 10m)], [vcbBank, tcbBank]));
            return voucher;
        }

        VoucherPostingChecker.Check(Credit(vcb.Id), Context(accounts, [vcbBank, tcbBank])).CanPost.ShouldBeTrue();
        Codes(VoucherPostingChecker.Check(Credit(tcb.Id), Context(accounts, [vcbBank, tcbBank]))).ShouldContain("voucher.bank_line_account");
        Codes(VoucherPostingChecker.Check(Credit(vcb.Id), Context(accounts, []))).ShouldContain("voucher.bank_missing");
    }

    [Fact]
    public void Apply_bank_binding_fills_ids_from_the_bound_accounts()
    {
        var vcb = Regime("11211");
        var other = Regime("711");
        var bank = BankAccount.Create("VCB", vcb.Id, new BankAccountInfo("001", null, null, null, null));

        var lines = VoucherPostingChecker.ApplyBankBinding(
            [new VoucherLineInput(vcb.Id, other.Id, 5m, CreditBankAccountId: Guid.CreateVersion7())], [bank]);

        lines[0].DebitBankAccountId.ShouldBe(bank.Id);
        lines[0].CreditBankAccountId.ShouldBeNull();
    }

    [Fact]
    public void An_unbound_deposit_account_warns_on_other_vouchers()
    {
        var deposit = Regime("112");
        var revenue = Regime("711");
        var voucher = General(VoucherType.General, new VoucherLineInput(deposit.Id, revenue.Id, 10m));

        var check = VoucherPostingChecker.Check(voucher, Context([deposit, revenue]));

        check.CanPost.ShouldBeTrue();
        check.Warnings.Select(w => w.Code).ShouldBe(["voucher.bank_gl_unbound"]);
    }

    [Fact]
    public void Opening_vouchers_are_not_postable_but_invoices_paid_on_entry_are_checked_normally()
    {
        var cash = Regime("111");
        var revenue = Regime("711");
        var opening = Voucher.Create(VoucherType.Opening, "DK00001", new VoucherHeader(Day, Day));
        opening.ReplaceLines([new VoucherLineInput(cash.Id, revenue.Id, 1m)]);
        var invoice = Voucher.Create(VoucherType.SalesInvoice, "BH00001", new VoucherHeader(Day, Day, PaymentMethod: PaymentMethod.Cash, PaymentAmount: 1m));
        invoice.ReplaceLines([new VoucherLineInput(cash.Id, revenue.Id, 1m)]);

        Codes(VoucherPostingChecker.Check(opening, Context([cash, revenue]))).ShouldBe(["voucher.type_not_supported"]);
        Codes(VoucherPostingChecker.Check(invoice, Context([cash, revenue]))).ShouldNotContain("voucher.immediate_payment_pending");
    }

    [Theory]
    [InlineData("131", true)]
    [InlineData("1311", true)]
    [InlineData("331", true)]
    [InlineData("141", true)]
    [InlineData("334", true)]
    [InlineData("111", false)]
    [InlineData("511", false)]
    public void Debt_accounts_are_recognised_by_number(string number, bool expected) =>
        VoucherPostingChecker.IsDebtAccount(number).ShouldBe(expected);

    [Fact]
    public void Cash_vouchers_need_a_cash_account_on_every_line()
    {
        var revenue = Regime("711");
        var receivable = Regime("131");
        var partner = new PartnerState(Guid.NewGuid(), "KH001", true);

        Codes(VoucherPostingChecker.Check(
            General(VoucherType.CashReceipt, new VoucherLineInput(receivable.Id, revenue.Id, 50m, PartnerId: partner.Id)),
            Context([receivable, revenue], partners: [partner]))).ShouldContain("voucher.cash_line_account");
    }

    [Fact]
    public void Offset_vouchers_are_payable_against_receivable_with_a_partner()
    {
        var payable = Regime("331");
        var receivable = Regime("131");
        var cash = Regime("111");
        var partner = new PartnerState(Guid.NewGuid(), "KH001", true);

        VoucherPostingChecker.Check(
            General(VoucherType.Offset, new VoucherLineInput(payable.Id, receivable.Id, 50m, PartnerId: partner.Id)),
            Context([payable, receivable], partners: [partner])).CanPost.ShouldBeTrue();
        Codes(VoucherPostingChecker.Check(
            General(VoucherType.Offset, new VoucherLineInput(payable.Id, cash.Id, 50m)),
            Context([payable, cash]))).ShouldContain("voucher.offset_accounts");
        Codes(VoucherPostingChecker.Check(
            General(VoucherType.Offset, new VoucherLineInput(payable.Id, receivable.Id, 50m)),
            Context([payable, receivable]))).ShouldContain("voucher.offset_partner");
    }
}

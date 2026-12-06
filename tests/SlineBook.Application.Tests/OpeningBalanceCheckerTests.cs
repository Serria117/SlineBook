using SlineBook.Application.Opening;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Application.Tests;

public class OpeningBalanceCheckerTests
{
    private static Account Regime(string number) =>
        Account.FromRegime(number, "TK " + number, 1, null, BalanceNature.Debit, AccountCategory.Asset, AccountOrigin.Regime);

    private static readonly IReadOnlySet<Guid> NoPartners = new HashSet<Guid>();

    [Fact]
    public void A_balanced_sheet_passes()
    {
        var cash = Regime("111");
        var capital = Regime("411");

        var result = OpeningBalanceChecker.Check(
            [new OpeningLineInput(cash.Id, LedgerSide.Debit, 500m), new OpeningLineInput(capital.Id, LedgerSide.Credit, 500m)],
            [cash, capital], [], NoPartners);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void An_unbalanced_sheet_is_refused()
    {
        var cash = Regime("111");
        var capital = Regime("411");

        var result = OpeningBalanceChecker.Check(
            [new OpeningLineInput(cash.Id, LedgerSide.Debit, 500m), new OpeningLineInput(capital.Id, LedgerSide.Credit, 400m)],
            [cash, capital], [], NoPartners);

        result.Error!.Code.ShouldBe("opening.unbalanced");
    }

    [Fact]
    public void Debt_accounts_need_a_partner_and_others_must_not_have_one()
    {
        var receivable = Regime("131");
        var cash = Regime("111");
        var partner = Guid.NewGuid();

        OpeningBalanceChecker.Check([new OpeningLineInput(receivable.Id, LedgerSide.Debit, 10m)], [receivable], [], NoPartners)
            .Error!.Code.ShouldBe("opening.partner_required");
        OpeningBalanceChecker.Check([new OpeningLineInput(cash.Id, LedgerSide.Debit, 10m, partner)], [cash], [], new HashSet<Guid> { partner })
            .Error!.Code.ShouldBe("opening.partner_not_allowed");
    }

    [Fact]
    public void Parent_accounts_amounts_and_duplicates_are_refused()
    {
        var bank = Regime("1121");
        var detail = Account.CreateDetail(bank, "11211", "VCB");
        var cash = Regime("111");

        OpeningBalanceChecker.Check([new OpeningLineInput(bank.Id, LedgerSide.Debit, 10m)], [bank, detail], [], NoPartners)
            .Error!.Code.ShouldBe("opening.not_postable");
        OpeningBalanceChecker.Check([new OpeningLineInput(cash.Id, LedgerSide.Debit, 0m)], [cash], [], NoPartners)
            .Error!.Code.ShouldBe("opening.amount_invalid");
        OpeningBalanceChecker.Check(
            [new OpeningLineInput(cash.Id, LedgerSide.Debit, 5m), new OpeningLineInput(cash.Id, LedgerSide.Debit, 5m)], [cash], [], NoPartners)
            .Error!.Code.ShouldBe("opening.duplicate");
    }

    [Fact]
    public void Bank_deposit_accounts_must_be_bound_to_a_bank_account()
    {
        var deposit = Regime("1121");

        OpeningBalanceChecker.Check([new OpeningLineInput(deposit.Id, LedgerSide.Debit, 10m)], [deposit], [], NoPartners)
            .Error!.Code.ShouldBe("opening.bank_required");
    }
}

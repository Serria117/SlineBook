using SlineBook.Domain.Banking;
using SlineBook.Domain.Common;
using SlineBook.Domain.Partners;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Domain.Tests;

public class LedgerEntryTests
{
    private static readonly DateOnly Day = new(2026, 12, 6);

    [Fact]
    public void A_posted_line_writes_two_entries_with_counter_accounts()
    {
        var cash = Guid.CreateVersion7();
        var payable = Guid.CreateVersion7();
        var partner = Guid.CreateVersion7();
        var bank = Guid.CreateVersion7();
        var voucher = Voucher.Create(VoucherType.CashPayment, "PC00001", new VoucherHeader(Day, Day));
        voucher.ReplaceLines([new VoucherLineInput(payable, cash, 500m, PartnerId: partner, CreditBankAccountId: bank)]);

        var entries = LedgerEntry.FromLine(voucher, voucher.Lines[0]);

        entries.Count.ShouldBe(2);
        entries[0].Side.ShouldBe(LedgerSide.Debit);
        entries[0].AccountId.ShouldBe(payable);
        entries[0].CounterAccountId.ShouldBe(cash);
        entries[0].BankAccountId.ShouldBeNull();
        entries[1].Side.ShouldBe(LedgerSide.Credit);
        entries[1].AccountId.ShouldBe(cash);
        entries[1].CounterAccountId.ShouldBe(payable);
        entries[1].BankAccountId.ShouldBe(bank);
        entries.ShouldAllBe(e => e.Amount == 500m && e.PartnerId == partner && e.PostingDate == Day && !e.IsOpening);
        entries.Select(e => e.Seq).ShouldBe([1, 2]);
    }

    [Fact]
    public void Opening_entries_have_one_side_and_no_counter_account()
    {
        var voucher = Voucher.Create(VoucherType.Opening, "DK00001", new VoucherHeader(Day, Day));
        var entry = LedgerEntry.Opening(voucher, 1, LedgerSide.Debit, Guid.CreateVersion7(), 1_000m);

        entry.IsOpening.ShouldBeTrue();
        entry.CounterAccountId.ShouldBeNull();
        Should.Throw<DomainException>(() => LedgerEntry.Opening(voucher, 2, LedgerSide.Debit, Guid.CreateVersion7(), 0m))
            .Code.ShouldBe("ledger.opening_invalid");
        var other = Voucher.Create(VoucherType.General, "NK00001", new VoucherHeader(Day, Day));
        Should.Throw<DomainException>(() => LedgerEntry.Opening(other, 1, LedgerSide.Debit, Guid.CreateVersion7(), 1m))
            .Code.ShouldBe("ledger.opening_voucher");
    }

    [Fact]
    public void Every_voucher_type_has_a_default_number_sequence()
    {
        var sequences = CodeSequence.VoucherDefaults();

        sequences.Count.ShouldBe(Enum.GetValues<VoucherType>().Length);
        sequences.Single(s => s.EntityType == CodeSequence.ForVoucher(VoucherType.CashPayment)).Next().ShouldBe("PC00001");
    }
}

public class BankAccountTests
{
    [Fact]
    public void Create_validates_and_builds_search_text()
    {
        var gl = Guid.CreateVersion7();
        var account = BankAccount.Create("VCB-001", gl, new BankAccountInfo("0011001234567", "Công ty TNHH Minh An", "VCB", "Vietcombank", "Chi nhánh Đà Nẵng"));

        account.GlAccountId.ShouldBe(gl);
        account.CodeNormalized.ShouldBe("VCB-001");
        account.SearchText.ShouldContain("da nang");
        account.SearchText.ShouldContain("0011001234567");
        account.IsActive.ShouldBeTrue();
    }

    [Fact]
    public void Code_number_and_gl_account_are_required()
    {
        var info = new BankAccountInfo("123", null, null, null, null);

        Should.Throw<DomainException>(() => BankAccount.Create("A B", Guid.CreateVersion7(), info)).Code.ShouldBe("bank_account.code_invalid");
        Should.Throw<DomainException>(() => BankAccount.Create("A", Guid.Empty, info)).Code.ShouldBe("bank_account.gl_required");
        Should.Throw<DomainException>(() => BankAccount.Create("A", Guid.CreateVersion7(), info with { AccountNumber = " " })).Code.ShouldBe("bank_account.number_invalid");
    }
}

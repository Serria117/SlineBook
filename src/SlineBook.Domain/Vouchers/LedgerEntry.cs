using SlineBook.Domain.Common;

namespace SlineBook.Domain.Vouchers;

public enum LedgerSide
{
    Debit = 1,
    Credit = 2,
}

/// <summary>
/// One side of a posted voucher line. A line writes two entries, each carrying the other account as its counter
/// account (ADR-032). Opening balances are single entries without a counter account. Entries are only ever
/// written by posting and deleted by unposting; they are never edited.
/// </summary>
public sealed class LedgerEntry : Entity
{
    private LedgerEntry()
    {
    }

    public Guid VoucherId { get; private set; }

    /// <summary>Null for opening balances, which have no Dr/Cr pair.</summary>
    public Guid? VoucherLineId { get; private set; }

    public DateOnly PostingDate { get; private set; }

    public LedgerSide Side { get; private set; }

    /// <summary>Always a leaf (posting) account.</summary>
    public Guid AccountId { get; private set; }

    public Guid? CounterAccountId { get; private set; }

    public decimal Amount { get; private set; }

    public Guid? PartnerId { get; private set; }

    public Guid? BankAccountId { get; private set; }

    public bool IsOpening { get; private set; }

    /// <summary>Order inside the voucher: line number, with the debit row before the credit row.</summary>
    public int Seq { get; private set; }

    /// <summary>The two entries of a posted line: debit side first.</summary>
    public static IReadOnlyList<LedgerEntry> FromLine(Voucher voucher, VoucherLine line) =>
    [
        new LedgerEntry
        {
            VoucherId = voucher.Id,
            VoucherLineId = line.Id,
            PostingDate = voucher.PostingDate,
            Side = LedgerSide.Debit,
            AccountId = line.DebitAccountId,
            CounterAccountId = line.CreditAccountId,
            Amount = line.Amount,
            PartnerId = line.PartnerId,
            BankAccountId = line.DebitBankAccountId,
            Seq = line.LineNo * 2 - 1,
        },
        new LedgerEntry
        {
            VoucherId = voucher.Id,
            VoucherLineId = line.Id,
            PostingDate = voucher.PostingDate,
            Side = LedgerSide.Credit,
            AccountId = line.CreditAccountId,
            CounterAccountId = line.DebitAccountId,
            Amount = line.Amount,
            PartnerId = line.PartnerId,
            BankAccountId = line.CreditBankAccountId,
            Seq = line.LineNo * 2,
        },
    ];

    /// <summary>A one-sided opening balance (quỹ, tài khoản ngân hàng, hóa đơn còn nợ).</summary>
    public static LedgerEntry Opening(
        Voucher voucher,
        int seq,
        LedgerSide side,
        Guid accountId,
        decimal amount,
        Guid? partnerId = null,
        Guid? bankAccountId = null)
    {
        if (voucher.Type != VoucherType.Opening)
        {
            throw new DomainException("ledger.opening_voucher", "Số dư đầu kỳ chỉ ghi từ chứng từ số dư đầu kỳ.");
        }

        if (accountId == Guid.Empty || amount <= 0m || !Enum.IsDefined(side))
        {
            throw new DomainException("ledger.opening_invalid", "Số dư đầu kỳ cần có TK, bên Nợ hoặc Có và số tiền lớn hơn 0.");
        }

        return new LedgerEntry
        {
            VoucherId = voucher.Id,
            PostingDate = voucher.PostingDate,
            Side = side,
            AccountId = accountId,
            Amount = amount,
            PartnerId = partnerId,
            BankAccountId = bankAccountId,
            IsOpening = true,
            Seq = seq,
        };
    }
}

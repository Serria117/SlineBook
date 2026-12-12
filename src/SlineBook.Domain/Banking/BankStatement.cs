using SlineBook.Domain.Common;

namespace SlineBook.Domain.Banking;

/// <summary>One imported bank statement file (ADR-067). Imported data is never edited, only deleted and read again.</summary>
public sealed class BankStatement : AuditableEntity
{
    public const int FileNameMaxLength = 260;
    public const int LayoutMaxLength = 80;

    private BankStatement()
    {
    }

    public Guid BankAccountId { get; private set; }

    /// <summary>Code of the layout the file was read with.</summary>
    public string LayoutCode { get; private set; } = string.Empty;

    public string FileName { get; private set; } = string.Empty;

    public DateOnly PeriodFrom { get; private set; }

    public DateOnly PeriodTo { get; private set; }

    public decimal? OpeningBalance { get; private set; }

    public decimal? ClosingBalance { get; private set; }

    public int LineCount { get; private set; }

    /// <summary>Lines of the file left out because an earlier import already holds them.</summary>
    public int DuplicateCount { get; private set; }

    public static BankStatement Create(Guid bankAccountId, string layoutCode, string fileName, DateOnly periodFrom, DateOnly periodTo,
        decimal? openingBalance, decimal? closingBalance, int lineCount, int duplicateCount)
    {
        if (bankAccountId == Guid.Empty || string.IsNullOrWhiteSpace(layoutCode) || lineCount <= 0)
        {
            throw new DomainException("bank_statement.invalid", "Sao kê cần tài khoản ngân hàng, mẫu đọc và ít nhất một giao dịch.");
        }

        var name = (fileName ?? string.Empty).Trim();
        return new BankStatement
        {
            BankAccountId = bankAccountId,
            LayoutCode = layoutCode,
            FileName = name.Length > FileNameMaxLength ? name[^FileNameMaxLength..] : name,
            PeriodFrom = periodFrom,
            PeriodTo = periodTo,
            OpeningBalance = openingBalance,
            ClosingBalance = closingBalance,
            LineCount = lineCount,
            DuplicateCount = duplicateCount,
        };
    }
}

/// <summary>Values of one transaction of a statement.</summary>
public sealed record BankTransaction(
    DateOnly PostingDate,
    DateOnly TransactionDate,
    TimeOnly? TransactionTime,
    string? Reference,
    decimal MoneyIn,
    decimal MoneyOut,
    decimal Fee,
    decimal FeeVat,
    decimal? Balance,
    string? CounterBank,
    string? CounterAccount,
    string? CounterName,
    string Description);

/// <summary>One transaction of an imported statement.</summary>
public sealed class BankStatementLine : Entity
{
    public const int ReferenceMaxLength = 100;
    public const int CounterMaxLength = 300;
    public const int DescriptionMaxLength = 1000;
    public const int FingerprintLength = 64;

    private BankStatementLine()
    {
    }

    public Guid StatementId { get; private set; }

    public Guid BankAccountId { get; private set; }

    /// <summary>Position in the statement, oldest first.</summary>
    public int Seq { get; private set; }

    public DateOnly PostingDate { get; private set; }

    public DateOnly TransactionDate { get; private set; }

    public TimeOnly? TransactionTime { get; private set; }

    public string? Reference { get; private set; }

    public decimal MoneyIn { get; private set; }

    public decimal MoneyOut { get; private set; }

    /// <summary>Bank charge taken on the same line, on top of <see cref="MoneyOut"/>.</summary>
    public decimal Fee { get; private set; }

    public decimal FeeVat { get; private set; }

    public decimal? Balance { get; private set; }

    public string? CounterBank { get; private set; }

    public string? CounterAccount { get; private set; }

    public string? CounterName { get; private set; }

    public string Description { get; private set; } = string.Empty;

    /// <summary>Identifies the transaction across imports; unique per bank account.</summary>
    public string Fingerprint { get; private set; } = string.Empty;

    public string SearchText { get; private set; } = string.Empty;

    public static BankStatementLine Create(Guid statementId, Guid bankAccountId, int seq, BankTransaction t, string fingerprint)
    {
        ArgumentNullException.ThrowIfNull(t);
        var line = new BankStatementLine
        {
            StatementId = statementId,
            BankAccountId = bankAccountId,
            Seq = seq,
            PostingDate = t.PostingDate,
            TransactionDate = t.TransactionDate,
            TransactionTime = t.TransactionTime,
            Reference = Cut(t.Reference, ReferenceMaxLength),
            MoneyIn = t.MoneyIn,
            MoneyOut = t.MoneyOut,
            Fee = t.Fee,
            FeeVat = t.FeeVat,
            Balance = t.Balance,
            CounterBank = Cut(t.CounterBank, CounterMaxLength),
            CounterAccount = Cut(t.CounterAccount, CounterMaxLength),
            CounterName = Cut(t.CounterName, CounterMaxLength),
            Description = Cut(t.Description, DescriptionMaxLength) ?? string.Empty,
            Fingerprint = fingerprint,
        };
        line.SearchText = Common.SearchText.Normalize(string.Join(' ', new[] { line.Reference, line.CounterAccount, line.CounterName, line.Description }.Where(v => !string.IsNullOrEmpty(v))));
        return line;
    }

    private static string? Cut(string? value, int max)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed.Length > max ? trimmed[..max] : trimmed;
    }
}

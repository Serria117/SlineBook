namespace SlineBook.Application.Banking.Statements;

/// <summary>What a statement column holds. The names are stored in saved layouts: do not rename.</summary>
public enum StatementField
{
    TransactionTime,
    PostingDate,
    Reference,
    Debit,
    Credit,
    Fee,
    FeeVat,
    Balance,
    CounterBank,
    CounterAccount,
    CounterName,
    Description,
}

/// <summary>
/// How one bank's statement is laid out (ADR-067). Columns are found by their title, never by position. Titles and
/// signatures are written folded: lower case, no diacritics, single spaces.
/// </summary>
/// <param name="Signatures">Text outside the transaction table that identifies the bank; empty for a user layout.</param>
/// <param name="ExactTitles">A user layout must match whole titles; a built-in one matches part of a title.</param>
/// <param name="ReadsTaxCode">False when the only tax code printed on the statement is the bank's own.</param>
public sealed record StatementLayout(
    string Code,
    string Name,
    IReadOnlyDictionary<StatementField, string> Columns,
    IReadOnlyList<string> Signatures,
    bool ExactTitles = false,
    bool ReadsTaxCode = true)
{
    public const string CustomPrefix = "custom:";

    public bool IsCustom => Code.StartsWith(CustomPrefix, StringComparison.Ordinal);
}

/// <summary>The layouts shipped with the application, each made from a real statement the owner supplied.</summary>
public static class BuiltInStatementLayouts
{
    public static IReadOnlyList<StatementLayout> All { get; } =
    [
        new("vcb", "Vietcombank", new Dictionary<StatementField, string>
        {
            [StatementField.TransactionTime] = "tnx date",
            [StatementField.PostingDate] = "ngay hieu luc",
            [StatementField.Reference] = "doc no",
            [StatementField.Debit] = "so tien ghi no",
            [StatementField.Credit] = "so tien ghi co",
            [StatementField.Balance] = "so du",
            [StatementField.Description] = "noi dung chi tiet",
        }, ["vietcombank"]),
        new("mb", "MB", new Dictionary<StatementField, string>
        {
            [StatementField.TransactionTime] = "ngay giao dich",
            [StatementField.PostingDate] = "ngay hach toan",
            [StatementField.Reference] = "but toan",
            [StatementField.Debit] = "phat sinh no",
            [StatementField.Credit] = "phat sinh co",
            [StatementField.Balance] = "so du",
            [StatementField.CounterName] = "don vi thu huong",
            [StatementField.Description] = "noi dung",
        }, ["ngan hang tmcp quan doi", "military commercial joint stock bank"]),
        new("tcb", "Techcombank", new Dictionary<StatementField, string>
        {
            [StatementField.TransactionTime] = "requesting date",
            [StatementField.PostingDate] = "transaction date",
            [StatementField.Reference] = "reference number",
            [StatementField.CounterBank] = "ngan hang doi ung",
            [StatementField.CounterAccount] = "tai khoan doi ung",
            [StatementField.CounterName] = "ten tai khoan doi ung",
            [StatementField.Description] = "dien giai",
            [StatementField.Debit] = "no/debit",
            [StatementField.Credit] = "co/credit",
            [StatementField.Fee] = "fee/interest",
            [StatementField.FeeVat] = "transaction vat",
            [StatementField.Balance] = "running balance",
        }, ["ky thuong viet nam", "techcombank"], ReadsTaxCode: false),
    ];
}

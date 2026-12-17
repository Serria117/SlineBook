using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Banking;
using SlineBook.Domain.Common;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Banking.Statements;

/// <summary>What importing a file would do. <see cref="Error"/> set means it cannot be imported as it is.</summary>
/// <param name="AccountMissing">The file was read but its bank account is not in the catalog yet, or none is chosen.</param>
/// <param name="NeedsMapping">No layout fits, or the one that does reads the amounts wrong: the user can map the columns.</param>
public sealed record StatementPreview(
    string FileName,
    string? LayoutName,
    Guid? BankAccountId,
    string? AccountNumber,
    DateOnly? PeriodFrom,
    DateOnly? PeriodTo,
    decimal? OpeningBalance,
    decimal? ClosingBalance,
    decimal MoneyIn,
    decimal MoneyOut,
    int LineCount,
    int DuplicateCount,
    string? Error,
    IReadOnlyList<string> Warnings,
    bool NeedsMapping,
    bool AccountMissing);

/// <param name="BankAccountId">Chosen by the user for a file that does not print its account number.</param>
public sealed record PreviewStatementQuery(string FileName, byte[] Content, Guid? BankAccountId = null);

public sealed record ImportStatementCommand(string FileName, byte[] Content, Guid? BankAccountId = null);

public sealed record ImportedStatement(Guid Id, int Added, int Duplicates);

/// <summary>Reading, checking and de-duplicating a statement file, shared by preview and import.</summary>
public sealed class StatementReading(
    IStatementSheetReader reader, StatementLayoutStore layouts, IDatasetDbContextFactory dbFactory, IDatasetContext dataset)
{
    internal sealed record Outcome(StatementPreview Preview, ParsedStatement? Statement, IReadOnlyList<(ParsedLine Line, string Fingerprint)> NewLines);

    internal async Task<Outcome> ReadAsync(string fileName, byte[] content, Guid? chosenAccountId, CancellationToken cancellationToken)
    {
        if (reader.Read(content) is not { } grid)
        {
            return Failed(fileName, StatementTexts.Unreadable);
        }

        var all = await layouts.LoadAsync(cancellationToken);
        if (StatementParser.Detect(grid, all) is not { } layout || StatementParser.Parse(grid, layout) is not { } statement)
        {
            return Failed(fileName, StatementTexts.UnknownLayout, needsMapping: true);
        }

        await using var db = dbFactory.Create();
        var accounts = await db.BankAccounts.AsNoTracking().OrderByDescending(a => a.IsActive).ThenBy(a => a.Code).ToListAsync(cancellationToken);
        BankAccount? account = null;
        string? error = null;
        var printed = Digits(statement.AccountNumber);
        if (printed.Length > 0)
        {
            account = accounts.FirstOrDefault(a => Digits(a.AccountNumber) == printed);
            if (account is null)
            {
                error = string.Format(CultureInfo.InvariantCulture, StatementTexts.AccountUnknown, statement.AccountNumber);
            }
            else if (chosenAccountId is { } chosen && chosen != account.Id)
            {
                error = string.Format(CultureInfo.InvariantCulture, StatementTexts.AccountDiffers, statement.AccountNumber);
            }
        }
        else
        {
            account = accounts.FirstOrDefault(a => a.Id == chosenAccountId);
            if (account is null)
            {
                error = StatementTexts.AccountRequired;
            }
        }

        if (statement.Currency is { } currency && currency != "VND")
        {
            error = string.Format(CultureInfo.InvariantCulture, StatementTexts.NotVnd, currency);
        }

        if (statement.Errors.Count > 0)
        {
            error = string.Join(" ", statement.Errors);
        }

        var warnings = new List<string>();
        var companyTaxCode = Digits(dataset.Session?.TaxCode);
        if (statement.TaxCode is { } taxCode && companyTaxCode.Length > 0 && Digits(taxCode) != companyTaxCode)
        {
            warnings.Add(string.Format(CultureInfo.InvariantCulture, StatementTexts.TaxCodeDiffers, taxCode));
        }

        if (!statement.BalanceChecked && statement.Lines.Count > 0)
        {
            warnings.Add(StatementTexts.NotChecked);
        }

        var newLines = new List<(ParsedLine, string)>();
        var duplicates = 0;
        if (account is not null)
        {
            var accountId = account.Id;
            var existing = (await db.BankStatementLines.AsNoTracking()
                    .Where(l => l.BankAccountId == accountId)
                    .Select(l => l.Fingerprint)
                    .ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.Ordinal);
            foreach (var (line, fingerprint) in Fingerprints(accountId, statement.Lines))
            {
                if (existing.Contains(fingerprint))
                {
                    duplicates++;
                }
                else
                {
                    newLines.Add((line, fingerprint));
                }
            }

            if (error is null && newLines.Count == 0)
            {
                error = StatementTexts.AllDuplicates;
            }
        }

        var preview = new StatementPreview(
            fileName, layout.Name, account?.Id, statement.AccountNumber, statement.PeriodFrom, statement.PeriodTo,
            statement.OpeningBalance, statement.ClosingBalance, statement.Lines.Sum(l => l.MoneyIn),
            statement.Lines.Sum(l => l.MoneyOut + l.Fee + l.FeeVat), statement.Lines.Count, duplicates, error, warnings, statement.Errors.Count > 0, account is null);
        return new Outcome(preview, statement, newLines);
    }

    /// <summary>
    /// A transaction is the same one when everything the bank prints about it agrees, the running balance included.
    /// Identical lines of one file (possible only without a balance) are told apart by their order.
    /// </summary>
    public static IEnumerable<(ParsedLine Line, string Fingerprint)> Fingerprints(Guid bankAccountId, IEnumerable<ParsedLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            var key = string.Join('|',
                bankAccountId.ToString("N"),
                line.PostingDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
                line.TransactionTime?.ToString("HHmmss", CultureInfo.InvariantCulture),
                Money(line.MoneyIn), Money(line.MoneyOut), Money(line.Fee), Money(line.FeeVat), Money(line.Balance),
                line.Reference,
                // Banks wrap the description with stray spaces, differently from one export to the next.
                string.Concat(line.Description.Where(c => !char.IsWhiteSpace(c))));
            var occurrence = seen.GetValueOrDefault(key);
            seen[key] = occurrence + 1;
            yield return (line, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key + "|" + occurrence.ToString(CultureInfo.InvariantCulture)))));
        }

        static string Money(decimal? value) => value?.ToString("0.00", CultureInfo.InvariantCulture) ?? string.Empty;
    }

    private static Outcome Failed(string fileName, string error, bool needsMapping = false) =>
        new(new StatementPreview(fileName, null, null, null, null, null, null, null, 0m, 0m, 0, 0, error, [], needsMapping, false), null, []);

    private static string Digits(string? value) => string.Concat((value ?? string.Empty).Where(char.IsAsciiDigit));
}

public sealed class PreviewStatementHandler(StatementReading reading, Authorizer authorizer)
    : IQueryHandler<PreviewStatementQuery, Result<StatementPreview>>
{
    public async Task<Result<StatementPreview>> HandleAsync(PreviewStatementQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherCreate) is { } forbidden)
        {
            return forbidden;
        }

        var read = await reading.ReadAsync(query.FileName, query.Content, query.BankAccountId, cancellationToken);
        return Result.Success(read.Preview);
    }
}

public sealed class ImportStatementHandler(StatementReading reading, IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<ImportStatementCommand, Result<ImportedStatement>>
{
    public async Task<Result<ImportedStatement>> HandleAsync(ImportStatementCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherCreate) is { } forbidden)
        {
            return forbidden;
        }

        // The file is read again here: what the screen showed is not trusted.
        var read = await reading.ReadAsync(command.FileName, command.Content, command.BankAccountId, cancellationToken);
        if (read.Preview.Error is not null || read.Statement is not { } parsed || read.Preview.BankAccountId is not { } accountId || read.NewLines.Count == 0)
        {
            return new Error("bank_statement.not_importable", read.Preview.Error ?? StatementTexts.UnknownLayout);
        }

        var statement = BankStatement.Create(
            accountId, parsed.Layout.Code, command.FileName,
            parsed.PeriodFrom ?? read.NewLines[0].Line.PostingDate, parsed.PeriodTo ?? read.NewLines[^1].Line.PostingDate,
            parsed.OpeningBalance, parsed.ClosingBalance, read.NewLines.Count, read.Preview.DuplicateCount);

        await using var db = dbFactory.Create();
        db.BankStatements.Add(statement);
        var seq = 0;
        foreach (var (l, fingerprint) in read.NewLines)
        {
            db.BankStatementLines.Add(BankStatementLine.Create(statement.Id, accountId, ++seq, new BankTransaction(
                l.PostingDate, l.TransactionDate, l.TransactionTime, l.Reference, l.MoneyIn, l.MoneyOut, l.Fee, l.FeeVat,
                l.Balance, l.CounterBank, l.CounterAccount, l.CounterName, l.Description), fingerprint));
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The unique index on (bank account, fingerprint): the same file imported from another tab meanwhile.
            return new Error("bank_statement.changed", StatementTexts.Changed);
        }

        return Result.Success(new ImportedStatement(statement.Id, read.NewLines.Count, read.Preview.DuplicateCount));
    }
}

public sealed record StatementListItem(
    Guid Id,
    string BankAccountCode,
    string? BankName,
    string AccountNumber,
    DateOnly PeriodFrom,
    DateOnly PeriodTo,
    decimal? OpeningBalance,
    decimal? ClosingBalance,
    int LineCount,
    int DuplicateCount,
    string FileName,
    DateTimeOffset ImportedAt,
    string? ImportedBy);

public sealed record ListStatementsQuery;

public sealed class ListStatementsHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<ListStatementsQuery, Result<IReadOnlyList<StatementListItem>>>
{
    public async Task<Result<IReadOnlyList<StatementListItem>>> HandleAsync(ListStatementsQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var statements = await db.BankStatements.AsNoTracking()
            .OrderByDescending(s => s.PeriodTo).ThenByDescending(s => s.CreatedAt)
            .ToListAsync(cancellationToken);
        var accounts = await db.BankAccounts.AsNoTracking().ToDictionaryAsync(a => a.Id, cancellationToken);
        IReadOnlyList<StatementListItem> items = statements.Select(s =>
        {
            accounts.TryGetValue(s.BankAccountId, out var a);
            return new StatementListItem(s.Id, a?.Code ?? string.Empty, a?.BankName ?? a?.BankCode, a?.AccountNumber ?? string.Empty,
                s.PeriodFrom, s.PeriodTo, s.OpeningBalance, s.ClosingBalance, s.LineCount, s.DuplicateCount, s.FileName, s.CreatedAt, s.CreatedBy);
        }).ToList();
        return Result.Success(items);
    }
}

public sealed record StatementLineDto(
    Guid Id,
    int Seq,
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

public sealed record GetStatementLinesQuery(Guid StatementId, string? Search = null);

public sealed class GetStatementLinesHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<GetStatementLinesQuery, Result<IReadOnlyList<StatementLineDto>>>
{
    public async Task<Result<IReadOnlyList<StatementLineDto>>> HandleAsync(GetStatementLinesQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var lines = db.BankStatementLines.AsNoTracking().Where(l => l.StatementId == query.StatementId);
        foreach (var term in SearchText.Terms(query.Search))
        {
            var current = term;
            lines = lines.Where(l => l.SearchText.Contains(current));
        }

        IReadOnlyList<StatementLineDto> items = await lines.OrderBy(l => l.Seq)
            .Select(l => new StatementLineDto(l.Id, l.Seq, l.PostingDate, l.TransactionDate, l.TransactionTime, l.Reference,
                l.MoneyIn, l.MoneyOut, l.Fee, l.FeeVat, l.Balance, l.CounterBank, l.CounterAccount, l.CounterName, l.Description))
            .ToListAsync(cancellationToken);
        return Result.Success(items);
    }
}

public sealed record DeleteStatementCommand(Guid Id);

public sealed class DeleteStatementHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<DeleteStatementCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteStatementCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherDelete) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        if (await db.BankStatements.SingleOrDefaultAsync(s => s.Id == command.Id, cancellationToken) is not { } statement)
        {
            return Result.Failure(new Error("bank_statement.not_found", StatementTexts.NotFound));
        }

        // Its lines go with it (cascade).
        db.BankStatements.Remove(statement);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>The top of a file no layout fits, for mapping its columns by hand.</summary>
/// <param name="HeaderRow">Index into <see cref="Rows"/> of the guessed title row.</param>
public sealed record StatementSample(IReadOnlyList<SheetRow> Rows, int HeaderRow);

public sealed record GetStatementSampleQuery(byte[] Content);

public sealed class GetStatementSampleHandler(IStatementSheetReader reader, Authorizer authorizer)
    : IQueryHandler<GetStatementSampleQuery, Result<StatementSample>>
{
    public const int SampleRows = 60;

    public Task<Result<StatementSample>> HandleAsync(GetStatementSampleQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherCreate) is { } forbidden)
        {
            return Task.FromResult<Result<StatementSample>>(forbidden);
        }

        if (reader.Read(query.Content) is not { Rows.Count: > 0 } grid)
        {
            return Task.FromResult<Result<StatementSample>>(new Error("bank_statement.unreadable", StatementTexts.Unreadable));
        }

        var rows = grid.Rows.Take(SampleRows).ToList();
        // The title row is the one with the most filled cells; the first of them wins.
        var header = rows.Select((row, index) => (row.Cells.Count, index)).OrderByDescending(r => r.Count).ThenBy(r => r.index).First().index;
        return Task.FromResult(Result.Success(new StatementSample(rows, header)));
    }
}

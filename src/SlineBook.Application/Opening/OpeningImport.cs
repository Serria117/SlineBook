using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Partners;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Opening;

/// <summary>One row of the opening balance workbook. Amounts are text in invariant format (digits and a dot).</summary>
public sealed record OpeningExcelRow(int RowNumber, string? AccountNumber, string? PartnerCode, string? Debit, string? Credit, string? RefNumber = null, string? RefDate = null);

/// <summary>Reads and writes the opening balance workbook (ClosedXML, in Infrastructure).</summary>
public interface IOpeningExcel
{
    byte[] Template();

    /// <summary>Reads the first sheet; throws <see cref="InvalidDataException"/> on a wrong file.</summary>
    IReadOnlyList<OpeningExcelRow> Read(Stream workbook);
}

public sealed record GetOpeningTemplateQuery;

public sealed class GetOpeningTemplateHandler(Authorizer authorizer, IOpeningExcel excel)
    : IQueryHandler<GetOpeningTemplateQuery, Result<byte[]>>
{
    public Task<Result<byte[]>> HandleAsync(GetOpeningTemplateQuery query, CancellationToken cancellationToken = default) =>
        Task.FromResult(authorizer.Require(PermissionCodes.OpeningManage) is { } forbidden
            ? Result.Failure<byte[]>(forbidden)
            : Result.Success(excel.Template()));
}

/// <summary>A row read from the workbook, with the account and partner found.</summary>
public sealed record OpeningImportLine(
    string AccountNumber,
    string AccountName,
    string? PartnerCode,
    string? PartnerName,
    decimal? Debit,
    decimal? Credit,
    string? RefNumber = null,
    DateOnly? RefDate = null);

public sealed record OpeningImportResult(IReadOnlyList<OpeningImportLine> Lines, IReadOnlyList<ImportIssue> Issues)
{
    public int Errors => Issues.Count(i => !i.IsWarning);
}

/// <summary>
/// Reads an opening balance workbook and matches accounts and partners. Nothing is saved: the screen shows the rows
/// so the user can review and fix them, then saves the whole sheet.
/// </summary>
public sealed record ReadOpeningExcelCommand(byte[] Content);

public sealed class ReadOpeningExcelHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer, IOpeningExcel excel)
    : ICommandHandler<ReadOpeningExcelCommand, Result<OpeningImportResult>>
{
    public async Task<Result<OpeningImportResult>> HandleAsync(ReadOpeningExcelCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.OpeningManage) is { } forbidden)
        {
            return forbidden;
        }

        IReadOnlyList<OpeningExcelRow> rows;
        try
        {
            using var stream = new MemoryStream(command.Content);
            rows = excel.Read(stream);
        }
        catch (InvalidDataException ex)
        {
            return new Error("opening.file_invalid", ex.Message);
        }

        await using var db = dbFactory.Create();
        var accounts = (await db.Accounts.AsNoTracking().Where(a => a.IsActive).ToListAsync(cancellationToken))
            .GroupBy(a => a.Number, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var codes = rows.Where(r => !string.IsNullOrWhiteSpace(r.PartnerCode)).Select(r => r.PartnerCode!.Trim()).Distinct().ToList();
        var partners = (await db.Partners.AsNoTracking().Where(p => p.IsActive && codes.Contains(p.Code)).Select(p => new { p.Code, p.Name }).ToListAsync(cancellationToken))
            .ToDictionary(p => p.Code, p => p.Name, StringComparer.OrdinalIgnoreCase);

        var lines = new List<OpeningImportLine>();
        var issues = new List<ImportIssue>();
        foreach (var row in rows)
        {
            var number = row.AccountNumber?.Trim();
            if (string.IsNullOrEmpty(number) || !accounts.TryGetValue(number, out var account))
            {
                issues.Add(new ImportIssue(row.RowNumber, $"Không tìm thấy tài khoản \"{number}\"."));
                continue;
            }

            var debit = Parse(row.Debit, row.RowNumber, "Dư Nợ", issues);
            var credit = Parse(row.Credit, row.RowNumber, "Dư Có", issues);
            if (debit is null && credit is null)
            {
                issues.Add(new ImportIssue(row.RowNumber, "Nhập dư Nợ hoặc dư Có."));
                continue;
            }

            if (debit is not null && credit is not null)
            {
                issues.Add(new ImportIssue(row.RowNumber, "Chỉ nhập một trong hai: dư Nợ hoặc dư Có."));
                continue;
            }

            string? partnerCode = null, partnerName = null;
            var code = row.PartnerCode?.Trim();
            if (!string.IsNullOrEmpty(code))
            {
                if (partners.TryGetValue(code, out var name))
                {
                    partnerCode = code;
                    partnerName = name;
                }
                else
                {
                    issues.Add(new ImportIssue(row.RowNumber, $"Không tìm thấy đối tượng \"{code}\"."));
                    continue;
                }
            }

            DateOnly? refDate = null;
            if (!string.IsNullOrWhiteSpace(row.RefDate))
            {
                if (DateOnly.TryParseExact(row.RefDate.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                {
                    refDate = parsed;
                }
                else
                {
                    issues.Add(new ImportIssue(row.RowNumber, $"Ngày hóa đơn \"{row.RefDate}\" không hợp lệ."));
                    continue;
                }
            }

            lines.Add(new OpeningImportLine(account.Number, account.Name, partnerCode, partnerName, debit, credit,
                string.IsNullOrWhiteSpace(row.RefNumber) ? null : row.RefNumber.Trim(), refDate));
        }

        return Result.Success(new OpeningImportResult(lines, issues));
    }

    private static decimal? Parse(string? text, int rowNumber, string column, List<ImportIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (!decimal.TryParse(text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) || value <= 0m)
        {
            issues.Add(new ImportIssue(rowNumber, $"{column} \"{text}\" không phải số lớn hơn 0."));
            return null;
        }

        return value;
    }
}

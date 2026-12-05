using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Common;
using SlineBook.Domain.Partners;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Partners;

/// <summary>One partner row of the Excel template (import and export use the same columns).</summary>
public sealed record PartnerExcelRow(
    int RowNumber,
    string? Code,
    string? Kind,
    string? Name,
    string? ShortName,
    string? TaxCode,
    string? BudgetUnitCode,
    string? Address,
    string? ProvinceCode,
    string? WardCode,
    string? Phone,
    string? Email,
    string? InvoiceEmail,
    string? Website,
    string? GroupCode,
    string? AccountCode,
    string? PaymentTermDays,
    string? CreditLimit,
    string? Note);

/// <summary>A problem found on one row; warnings do not stop the import.</summary>
public sealed record ImportIssue(int RowNumber, string Message, bool IsWarning = false);

/// <summary>Reads and writes partner workbooks (ClosedXML, in Infrastructure).</summary>
public interface IPartnerExcel
{
    byte[] Template(PartnerRoleType role);

    byte[] Export(PartnerRoleType role, IReadOnlyList<PartnerExcelRow> rows);

    /// <summary>Reads the first sheet of a workbook in the template layout; throws <see cref="InvalidDataException"/> on a wrong file.</summary>
    IReadOnlyList<PartnerExcelRow> Read(Stream workbook);

    /// <summary>The imported rows with an extra "Lỗi" column, for the user to fix and import again.</summary>
    byte[] ErrorReport(PartnerRoleType role, IReadOnlyList<PartnerExcelRow> rows, IReadOnlyList<ImportIssue> issues);
}

public sealed record ExportPartnersQuery(PartnerFilter Filter);

public sealed class ExportPartnersHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer, IPartnerExcel excel)
    : IQueryHandler<ExportPartnersQuery, Result<byte[]>>
{
    public async Task<Result<byte[]>> HandleAsync(ExportPartnersQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerExport) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var rows = await (await PartnerQueryable.FilterAsync(db, query.Filter, cancellationToken))
            .OrderBy(x => x.Partner.CodeNormalized)
            .ToListAsync(cancellationToken);
        var number = 1;
        var lines = rows.Select(x => new PartnerExcelRow(
                ++number,
                x.Partner.Code,
                PartnerTexts.Kind(x.Partner.Kind),
                x.Partner.Name,
                x.Partner.ShortName,
                x.Partner.TaxCode,
                x.Partner.BudgetUnitCode,
                x.Partner.Address,
                x.Partner.ProvinceCode,
                x.Partner.WardCode,
                x.Partner.Phone,
                x.Partner.Email,
                x.Partner.InvoiceEmail,
                x.Partner.Website,
                x.Group?.Code,
                x.Role.AccountCode,
                x.Role.PaymentTermDays?.ToString(CultureInfo.InvariantCulture),
                x.Role.CreditLimit?.ToString(CultureInfo.InvariantCulture),
                x.Partner.Note))
            .ToList();
        return Result.Success(excel.Export(query.Filter.Role, lines));
    }
}

public sealed record GetPartnerTemplateQuery(PartnerRoleType Role);

public sealed class GetPartnerTemplateHandler(Authorizer authorizer, IPartnerExcel excel) : IQueryHandler<GetPartnerTemplateQuery, Result<byte[]>>
{
    public Task<Result<byte[]>> HandleAsync(GetPartnerTemplateQuery query, CancellationToken cancellationToken = default) =>
        Task.FromResult(authorizer.Require(PermissionCodes.PartnerImport) is { } forbidden
            ? Result.Failure<byte[]>(forbidden)
            : Result.Success(excel.Template(query.Role)));
}

/// <summary>
/// Imports partners of one role from Excel (brief §7.4). Every row is checked; with <see cref="DryRun"/> nothing is
/// written. The import is all-or-nothing: when any row has an error nothing is saved and an error report is returned.
/// A row whose code exists updates that partner (and adds the role); a blank code takes the next automatic code.
/// </summary>
public sealed record ImportPartnersCommand(PartnerRoleType Role, byte[] Workbook, bool DryRun);

public sealed record ImportPartnersResult(
    int Rows,
    int Created,
    int Updated,
    IReadOnlyList<ImportIssue> Issues,
    bool Saved,
    byte[]? ErrorReport)
{
    public int Errors => Issues.Count(i => !i.IsWarning);
}

public sealed class ImportPartnersHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    IPartnerExcel excel,
    TaxCodeOptions taxOptions) : ICommandHandler<ImportPartnersCommand, Result<ImportPartnersResult>>
{
    public async Task<Result<ImportPartnersResult>> HandleAsync(ImportPartnersCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerImport) is { } forbidden)
        {
            return forbidden;
        }

        IReadOnlyList<PartnerExcelRow> rows;
        try
        {
            using var stream = new MemoryStream(command.Workbook);
            rows = excel.Read(stream);
        }
        catch (InvalidDataException ex)
        {
            return new Error("import.bad_file", ex.Message);
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var sequence = await db.LockCodeSequenceAsync(CodeSequence.ForRole(command.Role), cancellationToken);
        var allGroups = await db.PartnerGroups.AsNoTracking().ToDictionaryAsync(g => g.Id, cancellationToken);
        var groups = allGroups.Values.Where(g => g.RoleType == command.Role).ToList();
        var accounts = (await db.Accounts.AsNoTracking().Where(a => a.IsActive).Select(a => a.Number).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        var taxCodes = (await db.Partners.AsNoTracking().Where(p => p.TaxCode != null).Select(p => new { p.Id, p.TaxCode }).ToListAsync(cancellationToken))
            .Select(p => (p.Id, TaxCode: p.TaxCode!)).ToList();

        var issues = new List<ImportIssue>();
        var seenCodes = new HashSet<string>(StringComparer.Ordinal);
        var created = 0;
        var updated = 0;
        foreach (var row in rows)
        {
            try
            {
                var settings = RoleSettings(command.Role, row, groups, accounts);
                var kind = ParseKind(row.Kind);
                var info = new PartnerInfo(row.Name ?? string.Empty, row.ShortName, row.TaxCode, row.BudgetUnitCode, row.Address, row.ProvinceCode,
                    row.WardCode, row.Phone, row.Email, row.InvoiceEmail, row.Website, row.Note);
                if (TaxCodeCheck.Validate(row.TaxCode, taxOptions) is { } taxError)
                {
                    throw new DomainException("partner.tax_code_format", taxError);
                }

                Partner partner;
                if (string.IsNullOrWhiteSpace(row.Code))
                {
                    if (sequence is null)
                    {
                        throw new DomainException("sequence.not_found", PartnerTexts.SequenceNotFound);
                    }

                    var code = await PartnerCodes.NextFreeAsync(db, sequence, cancellationToken);
                    while (!seenCodes.Add(Partner.Normalize(code)))
                    {
                        sequence.Consume(code);
                        code = sequence.Next();
                    }

                    partner = Partner.Create(code, kind, info);
                    db.Partners.Add(partner);
                    created++;
                }
                else
                {
                    var normalized = Partner.Normalize(row.Code);
                    if (!seenCodes.Add(normalized))
                    {
                        throw new DomainException("import.duplicate_code", $"Mã {row.Code.Trim()} xuất hiện nhiều lần trong file.");
                    }

                    var existing = await db.Partners.Include(p => p.Roles).SingleOrDefaultAsync(p => p.CodeNormalized == normalized, cancellationToken);
                    if (existing is null)
                    {
                        partner = Partner.Create(row.Code, kind, info);
                        db.Partners.Add(partner);
                        created++;
                    }
                    else
                    {
                        partner = existing;
                        partner.Update(kind, info);
                        updated++;
                    }
                }

                var roles = partner.Roles
                    .Where(r => r.Role != command.Role)
                    .Select(r => new PartnerRoleSettings(r.Role, r.GroupId, r.AccountCode, r.PaymentTermDays, r.CreditLimit, r.EmployeeInChargeId))
                    .Append(settings)
                    .ToList();
                partner.SetRoles(roles, allGroups);
                sequence?.Consume(partner.Code);

                if (partner.TaxCode is { } tax && taxCodes.Any(t => t.TaxCode == tax && t.Id != partner.Id))
                {
                    issues.Add(new ImportIssue(row.RowNumber, $"Mã số thuế {tax} trùng với đối tượng khác.", IsWarning: true));
                }

                if (partner.TaxCode is not null)
                {
                    taxCodes.Add((partner.Id, partner.TaxCode));
                }
            }
            catch (DomainException ex)
            {
                issues.Add(new ImportIssue(row.RowNumber, ex.Message));
            }
        }

        var hasErrors = issues.Any(i => !i.IsWarning);
        var save = !command.DryRun && !hasErrors && rows.Count > 0;
        if (save)
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        else
        {
            await transaction.RollbackAsync(cancellationToken);
        }

        return Result.Success(new ImportPartnersResult(
            rows.Count,
            created,
            updated,
            issues.OrderBy(i => i.RowNumber).ToList(),
            save,
            issues.Count > 0 ? excel.ErrorReport(command.Role, rows, issues) : null));
    }

    private static PartnerKind ParseKind(string? kind) =>
        SearchText.Normalize(kind) switch
        {
            "" or "to chuc" or "organization" => PartnerKind.Organization,
            "ca nhan" or "individual" => PartnerKind.Individual,
            _ => throw new DomainException("import.kind_invalid", $"Loại \"{kind}\" không hợp lệ: ghi Tổ chức hoặc Cá nhân."),
        };

    private static PartnerRoleSettings RoleSettings(PartnerRoleType role, PartnerExcelRow row, List<PartnerGroup> groups, HashSet<string> accounts)
    {
        Guid? groupId = null;
        if (!string.IsNullOrWhiteSpace(row.GroupCode))
        {
            var code = row.GroupCode.Trim().ToUpperInvariant();
            var group = groups.FirstOrDefault(g => g.CodeNormalized == code)
                ?? throw new DomainException("import.group_invalid", $"Không có nhóm mã {row.GroupCode.Trim()}.");
            groupId = group.Id;
        }

        var account = string.IsNullOrWhiteSpace(row.AccountCode) ? null : row.AccountCode.Trim();
        if (account is not null && !accounts.Contains(account))
        {
            throw new DomainException("partner.account_invalid", string.Format(CultureInfo.CurrentCulture, PartnerTexts.AccountInvalid, account));
        }

        int? term = null;
        if (!string.IsNullOrWhiteSpace(row.PaymentTermDays))
        {
            term = int.TryParse(row.PaymentTermDays.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var days)
                ? days
                : throw new DomainException("import.term_invalid", $"Hạn nợ \"{row.PaymentTermDays}\" phải là số ngày.");
        }

        decimal? limit = null;
        if (!string.IsNullOrWhiteSpace(row.CreditLimit))
        {
            limit = decimal.TryParse(row.CreditLimit.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
                ? value
                : throw new DomainException("import.limit_invalid", $"Hạn mức \"{row.CreditLimit}\" phải là số.");
        }

        return new PartnerRoleSettings(role, groupId, account, term, limit);
    }
}

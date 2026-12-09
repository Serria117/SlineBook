using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Master;
using SlineBook.Domain.Policies;

namespace SlineBook.Application.Datasets;

public sealed record DatasetSummary(
    Guid Id,
    string Alias,
    string DatabaseName,
    string RegimeCode,
    DateOnly AccountingStartDate,
    int FiscalYearStartMonth,
    DatasetStatus Status,
    DateTimeOffset LastChangedAt,
    BusinessSector Sectors = BusinessSector.Trade,
    VatMethod VatMethod = VatMethod.Deduction);

public sealed record CompanyDatasets(Guid CompanyId, string CompanyName, string? TaxCode, IReadOnlyList<DatasetSummary> Datasets);

/// <param name="CompanyId">Only datasets of this company; null = all accessible datasets.</param>
public sealed record ListDatasetsQuery(Guid? CompanyId = null);

/// <summary>Datasets the signed-in user can open, grouped by company ("Bước 2" of the start window).</summary>
public sealed class ListDatasetsHandler(IMasterDbContextFactory dbFactory, ICurrentSession session)
    : IQueryHandler<ListDatasetsQuery, Result<IReadOnlyList<CompanyDatasets>>>
{
    public async Task<Result<IReadOnlyList<CompanyDatasets>>> HandleAsync(ListDatasetsQuery query, CancellationToken cancellationToken = default)
    {
        if (new Authorizer(session).RequireSignedIn() is { } error)
        {
            return error;
        }

        var user = session.User!;
        await using var db = dbFactory.Create();

        var datasets = db.Datasets.AsNoTracking().Where(d => d.Status != DatasetStatus.Archived);
        if (query.CompanyId is { } companyId)
        {
            datasets = datasets.Where(d => d.CompanyId == companyId);
        }

        if (!user.IsSystemAdmin)
        {
            datasets = datasets.Where(d => db.UserDatasetRoles.Any(r => r.UserId == user.Id && r.DatasetId == d.Id));
        }

        var rows = await (
            from d in datasets
            join c in db.Companies.AsNoTracking() on d.CompanyId equals c.Id
            orderby c.Name, d.Alias
            select new { Company = c, Dataset = d })
            .ToListAsync(cancellationToken);

        IReadOnlyList<CompanyDatasets> result = rows
            .GroupBy(r => r.Company.Id)
            .Select(g => new CompanyDatasets(
                g.Key,
                g.First().Company.Name,
                g.First().Company.TaxCode,
                g.Select(r => new DatasetSummary(
                    r.Dataset.Id,
                    r.Dataset.Alias,
                    r.Dataset.DatabaseName,
                    r.Dataset.RegimeCode,
                    r.Dataset.AccountingStartDate,
                    r.Dataset.FiscalYearStartMonth,
                    r.Dataset.Status,
                    r.Dataset.UpdatedAt ?? r.Dataset.CreatedAt,
                    r.Dataset.Sectors,
                    r.Dataset.VatMethod)).ToList()))
            .ToList();

        return Result.Success(result);
    }
}

public sealed record CompanyOption(
    Guid Id,
    string Name,
    string? TaxCode,
    string? Address = null,
    int DatasetCount = 0);

public sealed record ListCompaniesQuery;

/// <summary>
/// Companies ("đơn vị làm việc") the user can pick on the login screen: every active company for a system
/// administrator, otherwise only companies with at least one dataset the user has a role on.
/// </summary>
public sealed class ListCompaniesHandler(IMasterDbContextFactory dbFactory, ICurrentSession session)
    : IQueryHandler<ListCompaniesQuery, Result<IReadOnlyList<CompanyOption>>>
{
    public async Task<Result<IReadOnlyList<CompanyOption>>> HandleAsync(ListCompaniesQuery query, CancellationToken cancellationToken = default)
    {
        if (new Authorizer(session).RequireSignedIn() is { } error)
        {
            return error;
        }

        var user = session.User!;
        await using var db = dbFactory.Create();
        var companiesQuery = db.Companies.AsNoTracking().Where(c => c.IsActive);
        if (!user.IsSystemAdmin)
        {
            companiesQuery = companiesQuery.Where(c => db.Datasets.Any(d =>
                d.CompanyId == c.Id
                && d.Status != DatasetStatus.Archived
                && db.UserDatasetRoles.Any(r => r.UserId == user.Id && r.DatasetId == d.Id)));
        }

        IReadOnlyList<CompanyOption> companies = await companiesQuery
            .OrderBy(c => c.Name)
            .Select(c => new CompanyOption(
                c.Id,
                c.Name,
                c.TaxCode,
                c.Address,
                user.IsSystemAdmin
                    ? db.Datasets.Count(d => d.CompanyId == c.Id && d.Status != DatasetStatus.Archived)
                    : db.Datasets.Count(d =>
                        d.CompanyId == c.Id
                        && d.Status != DatasetStatus.Archived
                        && db.UserDatasetRoles.Any(r => r.UserId == user.Id && r.DatasetId == d.Id))))
            .ToListAsync(cancellationToken);
        return Result.Success(companies);
    }
}

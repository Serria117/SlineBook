using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Master;

namespace SlineBook.Application.Datasets;

public sealed record DatasetSummary(
    Guid Id,
    string Alias,
    string DatabaseName,
    string RegimeCode,
    DateOnly AccountingStartDate,
    int FiscalYearStartMonth,
    DatasetStatus Status,
    DateTimeOffset LastChangedAt);

public sealed record CompanyDatasets(Guid CompanyId, string CompanyName, string? TaxCode, IReadOnlyList<DatasetSummary> Datasets);

public sealed record ListDatasetsQuery;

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
                    r.Dataset.UpdatedAt ?? r.Dataset.CreatedAt)).ToList()))
            .ToList();

        return Result.Success(result);
    }
}

public sealed record CompanyOption(Guid Id, string Name, string? TaxCode);

public sealed record ListCompaniesQuery;

public sealed class ListCompaniesHandler(IMasterDbContextFactory dbFactory, ICurrentSession session)
    : IQueryHandler<ListCompaniesQuery, Result<IReadOnlyList<CompanyOption>>>
{
    public async Task<Result<IReadOnlyList<CompanyOption>>> HandleAsync(ListCompaniesQuery query, CancellationToken cancellationToken = default)
    {
        if (new Authorizer(session).RequireSystemAdmin() is { } error)
        {
            return error;
        }

        await using var db = dbFactory.Create();
        IReadOnlyList<CompanyOption> companies = await db.Companies.AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.Name)
            .Select(c => new CompanyOption(c.Id, c.Name, c.TaxCode))
            .ToListAsync(cancellationToken);
        return Result.Success(companies);
    }
}

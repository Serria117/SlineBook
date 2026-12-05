using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Datasets;
using SlineBook.Domain.Master;
using SlineBook.Domain.Policies;
using SlineBook.Regimes.Catalog;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Datasets;

/// <summary>Step 1 of opening a dataset: does its database need an upgrade?</summary>
public sealed record CheckDatasetUpgradeQuery(Guid DatasetId);

/// <param name="NewPackageVersion">Newer regime package version available for the dataset, or null.</param>
public sealed record DatasetUpgradeInfo(Guid DatasetId, string Alias, string DatabaseName, IReadOnlyList<string> PendingMigrations, string? NewPackageVersion = null)
{
    public bool UpgradeRequired => PendingMigrations.Count > 0 || NewPackageVersion is not null;
}

public sealed class CheckDatasetUpgradeHandler(
    IMasterDbContextFactory dbFactory,
    IDatasetDatabaseManager databases,
    IRegimeCatalog regimes,
    ICurrentSession session) : IQueryHandler<CheckDatasetUpgradeQuery, Result<DatasetUpgradeInfo>>
{
    public async Task<Result<DatasetUpgradeInfo>> HandleAsync(CheckDatasetUpgradeQuery query, CancellationToken cancellationToken = default)
    {
        var access = await DatasetAccess.LoadAsync(dbFactory, session, query.DatasetId, cancellationToken);
        if (access.IsFailure)
        {
            return access.Error!;
        }

        var dataset = access.Value.Dataset;
        var pending = await databases.GetPendingMigrationsAsync(dataset.DatabaseName, cancellationToken);
        var package = regimes.Find(dataset.RegimeCode);
        var newVersion = package is not null && PackageVersions.IsNewer(package.Version, dataset.RegimeVersion) ? package.Version : null;
        return Result.Success(new DatasetUpgradeInfo(dataset.Id, dataset.Alias, dataset.DatabaseName, pending, newVersion));
    }
}

/// <summary>Applies pending migrations after the user confirmed (and was advised to back up first).</summary>
public sealed record UpgradeDatasetCommand(Guid DatasetId);

public sealed class UpgradeDatasetHandler(
    IMasterDbContextFactory dbFactory,
    IDatasetDatabaseManager databases,
    IDatasetSeeder seeder,
    IRegimeCatalog regimes,
    ICurrentSession session,
    IClock clock) : ICommandHandler<UpgradeDatasetCommand, Result>
{
    public async Task<Result> HandleAsync(UpgradeDatasetCommand command, CancellationToken cancellationToken = default)
    {
        var access = await DatasetAccess.LoadAsync(dbFactory, session, command.DatasetId, cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure(access.Error!);
        }

        if (!access.Value.Has(PermissionCodes.DatasetUpgrade))
        {
            return Result.Failure(new Error("auth.forbidden", AppMessages.Forbidden));
        }

        var dataset = access.Value.Dataset;
        await databases.MigrateAsync(dataset.DatabaseName, cancellationToken);

        // Datasets created before P3 get their chart of accounts here; newer package versions add accounts.
        var package = regimes.Find(dataset.RegimeCode);
        if (package is null)
        {
            return Result.Success();
        }

        var targetVersion = PackageVersions.IsNewer(package.Version, dataset.RegimeVersion) ? package.Version : dataset.RegimeVersion;
        var policies = new InitialPolicies(Sectors: dataset.Sectors, VatMethod: dataset.VatMethod);
        await seeder.UpgradeAsync(
            dataset.DatabaseName,
            new DatasetSeedOptions(dataset.RegimeCode, package.Version, dataset.AccountingStartDate, dataset.FiscalYearStartMonth, false, policies),
            cancellationToken);

        if (targetVersion != dataset.RegimeVersion)
        {
            await using var db = dbFactory.Create();
            var saved = await db.Datasets.SingleAsync(d => d.Id == dataset.Id, cancellationToken);
            saved.SetRegimeVersion(targetVersion);
            saved.UpdatedAt = clock.Now;
            saved.UpdatedBy = session.User?.UserName;
            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}

/// <summary>Step 2: builds the <see cref="DatasetSession"/> that each tab's <see cref="IDatasetContext"/> receives.</summary>
public sealed record OpenDatasetQuery(Guid DatasetId, int? FiscalYear = null);

public sealed class OpenDatasetHandler(
    IMasterDbContextFactory dbFactory,
    ICurrentSession session,
    IClock clock) : IQueryHandler<OpenDatasetQuery, Result<DatasetSession>>
{
    public async Task<Result<DatasetSession>> HandleAsync(OpenDatasetQuery query, CancellationToken cancellationToken = default)
    {
        var access = await DatasetAccess.LoadAsync(dbFactory, session, query.DatasetId, cancellationToken);
        if (access.IsFailure)
        {
            return access.Error!;
        }

        var (dataset, company, permissions) = (access.Value.Dataset, access.Value.Company, access.Value.Permissions);
        if (dataset.Status != DatasetStatus.Ready)
        {
            return new Error("dataset.not_ready", AppMessages.DatasetNotReady);
        }

        var fiscalYear = query.FiscalYear is { } year
            ? new FiscalYear(year, dataset.FiscalYearStartMonth)
            : FiscalYear.Containing(clock.Today, dataset.FiscalYearStartMonth);

        return Result.Success(new DatasetSession(
            dataset.Id,
            dataset.Alias,
            dataset.DatabaseName,
            company.Id,
            company.Name,
            company.TaxCode,
            dataset.RegimeCode,
            dataset.RegimeVersion,
            dataset.AccountingStartDate,
            fiscalYear,
            permissions)
        {
            Sectors = dataset.Sectors,
            FiscalYearStartMonth = dataset.FiscalYearStartMonth,
        });
    }
}

/// <summary>Loads a dataset and the permissions the signed-in user holds on it.</summary>
internal sealed record DatasetAccess(Dataset Dataset, Company Company, IReadOnlySet<string> Permissions)
{
    public bool Has(string permission) => Permissions.Contains(permission);

    public static async Task<Result<DatasetAccess>> LoadAsync(
        IMasterDbContextFactory dbFactory,
        ICurrentSession session,
        Guid datasetId,
        CancellationToken cancellationToken)
    {
        if (new Authorizer(session).RequireSignedIn() is { } error)
        {
            return error;
        }

        var user = session.User!;
        await using var db = dbFactory.Create();
        var row = await (
            from d in db.Datasets.AsNoTracking()
            join c in db.Companies.AsNoTracking() on d.CompanyId equals c.Id
            where d.Id == datasetId
            select new { d, c }).SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return new Error("dataset.not_found", AppMessages.DatasetNotFound);
        }

        IReadOnlySet<string> permissions;
        if (user.IsSystemAdmin)
        {
            permissions = PermissionCodes.All.ToHashSet(StringComparer.Ordinal);
        }
        else
        {
            var granted = await (
                from udr in db.UserDatasetRoles
                join rp in db.RolePermissions on udr.RoleId equals rp.RoleId
                where udr.UserId == user.Id && udr.DatasetId == datasetId
                select rp.Permission).Distinct().ToListAsync(cancellationToken);
            if (granted.Count == 0 && !await db.UserDatasetRoles.AnyAsync(r => r.UserId == user.Id && r.DatasetId == datasetId, cancellationToken))
            {
                return new Error("auth.forbidden", AppMessages.Forbidden);
            }

            permissions = granted.ToHashSet(StringComparer.Ordinal);
        }

        return Result.Success(new DatasetAccess(row.d, row.c, permissions));
    }
}

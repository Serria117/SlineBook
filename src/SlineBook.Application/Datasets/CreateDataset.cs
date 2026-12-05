using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Datasets;
using SlineBook.Domain.Master;
using SlineBook.Domain.TaxCodes;
using SlineBook.Regimes.Catalog;

namespace SlineBook.Application.Datasets;

/// <summary>New company entered in the "create dataset" dialog.</summary>
public sealed record NewCompanyInput(string Name, string? TaxCode, string? Address);

/// <summary>
/// Creates a dataset: either for an existing company (<see cref="CompanyId"/>) or a new one (<see cref="NewCompany"/>).
/// The user picks the regime and the accounting start date freely (no legal effective-date check, decision 2026-12-05).
/// </summary>
public sealed record CreateDatasetCommand(
    Guid? CompanyId,
    NewCompanyInput? NewCompany,
    string Alias,
    string RegimeCode,
    DateOnly AccountingStartDate,
    int FiscalYearStartMonth = 1,
    bool IncludeSuggestedAccounts = false);

public sealed record CreatedDataset(Guid DatasetId, Guid CompanyId, string DatabaseName);

public sealed class CreateDatasetValidator : AbstractValidator<CreateDatasetCommand>
{
    public CreateDatasetValidator(IRegimeCatalog regimes)
    {
        RuleFor(c => c.Alias).Must(a => !string.IsNullOrWhiteSpace(a)).WithMessage(AppMessages.AliasRequired);
        RuleFor(c => c.Alias).Must(a => (a ?? string.Empty).Trim().Length <= Dataset.AliasMaxLength).WithMessage(AppMessages.AliasTooLong);
        RuleFor(c => c).Must(c => c.CompanyId is not null || c.NewCompany is not null).WithMessage(AppMessages.CompanyRequired);
        RuleFor(c => c.NewCompany!.Name).NotEmpty().WithMessage(AppMessages.CompanyNameRequired).When(c => c.CompanyId is null && c.NewCompany is not null);
        RuleFor(c => c.NewCompany!.TaxCode)
            .Must(t => string.IsNullOrWhiteSpace(t) || TaxCode.TryParse(t, out _))
            .WithMessage(AppMessages.TaxCodeInvalid)
            .When(c => c.CompanyId is null && c.NewCompany is not null);
        RuleFor(c => c.RegimeCode).NotEmpty().WithMessage(AppMessages.RegimeRequired);
        RuleFor(c => c.RegimeCode).Must(code => regimes.Find(code) is not null).WithMessage(AppMessages.RegimeUnknown)
            .When(c => !string.IsNullOrWhiteSpace(c.RegimeCode));
        RuleFor(c => c.FiscalYearStartMonth).InclusiveBetween(1, 12).WithMessage(AppMessages.FiscalMonthInvalid);
    }
}

/// <summary>
/// Steps: validate → reserve alias + database name in master (status Provisioning) → CREATE DATABASE →
/// migrate → seed → mark Ready. If a physical step fails, the database is dropped and the master rows removed.
/// </summary>
public sealed class CreateDatasetHandler(
    IMasterDbContextFactory dbFactory,
    IDatasetDatabaseManager databases,
    IDatasetSeeder seeder,
    IRegimeCatalog regimes,
    ICurrentSession session,
    IClock clock,
    ILogger<CreateDatasetHandler> logger) : ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>
{
    public async Task<Result<CreatedDataset>> HandleAsync(CreateDatasetCommand command, CancellationToken cancellationToken = default)
    {
        if (new Authorizer(session).RequireSystemAdmin() is { } forbidden)
        {
            return forbidden;
        }

        var validation = await new CreateDatasetValidator(regimes).ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Error.Validation(validation.Errors[0].ErrorMessage);
        }

        if (!await databases.CanCreateDatabasesAsync(cancellationToken))
        {
            return new Error("dataset.no_createdb", AppMessages.NoCreateDbPermission);
        }

        var regime = regimes.Find(command.RegimeCode)!;
        var alias = Dataset.NormalizeAlias(command.Alias);
        var actor = session.User!.UserName;

        Dataset dataset;
        await using (var db = dbFactory.Create())
        {
            var aliasKey = Dataset.AliasKeyOf(alias);
            if (await db.Datasets.AnyAsync(d => d.AliasKey == aliasKey, cancellationToken))
            {
                return new Error("dataset.alias_taken", AppMessages.AliasTaken);
            }

            Company company;
            if (command.CompanyId is { } companyId)
            {
                var existing = await db.Companies.SingleOrDefaultAsync(c => c.Id == companyId, cancellationToken);
                if (existing is null)
                {
                    return new Error("company.not_found", AppMessages.CompanyNotFound);
                }

                company = existing;
            }
            else
            {
                var input = command.NewCompany!;
                var taxCode = string.IsNullOrWhiteSpace(input.TaxCode) ? null : TaxCode.Parse(input.TaxCode);
                company = new Company(input.Name, taxCode, input.Address) { CreatedAt = clock.Now, CreatedBy = actor };
                db.Companies.Add(company);
            }

            // Names reserved in master (even while provisioning) plus names already on the server.
            var taken = new HashSet<string>(await databases.ListDatabaseNamesAsync(cancellationToken), StringComparer.Ordinal);
            taken.UnionWith(await db.Datasets.Select(d => d.DatabaseName).ToListAsync(cancellationToken));
            var companyTaxCode = company.TaxCode is null ? null : TaxCode.Parse(company.TaxCode);
            var databaseName = DatabaseNaming.NextAvailable(companyTaxCode, taken);

            dataset = new Dataset(
                company.Id,
                alias,
                databaseName,
                regime.Code,
                regime.Version,
                command.AccountingStartDate,
                command.FiscalYearStartMonth)
            {
                CreatedAt = clock.Now,
                CreatedBy = actor,
            };
            db.Datasets.Add(dataset);
            db.DatasetRegimeHistory.Add(new DatasetRegimeHistory(dataset.Id, regime.Code, regime.Version, command.AccountingStartDate, null));

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                // Another user created the same alias at the same moment.
                return new Error("dataset.alias_taken", AppMessages.AliasTaken);
            }
        }

        var created = false;
        try
        {
            await databases.CreateDatabaseAsync(dataset.DatabaseName, cancellationToken);
            created = true;
            await databases.MigrateAsync(dataset.DatabaseName, cancellationToken);
            await seeder.SeedAsync(
                dataset.DatabaseName,
                new DatasetSeedOptions(regime.Code, regime.Version, command.AccountingStartDate, command.FiscalYearStartMonth, command.IncludeSuggestedAccounts),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Provisioning dataset {DatabaseName} failed; rolling back", dataset.DatabaseName);
            await RollbackAsync(dataset, created);
            return ex is MissingCreateDbPermissionException
                ? new Error("dataset.no_createdb", AppMessages.NoCreateDbPermission)
                : new Error("dataset.provisioning_failed", $"Không tạo được dữ liệu: {ex.Message}");
        }

        await using (var db = dbFactory.Create())
        {
            var saved = await db.Datasets.SingleAsync(d => d.Id == dataset.Id, cancellationToken);
            saved.MarkReady();
            saved.UpdatedAt = clock.Now;
            saved.UpdatedBy = actor;
            await db.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation("Dataset {Alias} created in database {DatabaseName}", dataset.Alias, dataset.DatabaseName);
        return Result.Success(new CreatedDataset(dataset.Id, dataset.CompanyId, dataset.DatabaseName));
    }

    private async Task RollbackAsync(Dataset dataset, bool databaseCreated)
    {
        try
        {
            if (databaseCreated)
            {
                await databases.DropDatabaseAsync(dataset.DatabaseName, CancellationToken.None);
            }

            await using var db = dbFactory.Create();
            await db.DatasetRegimeHistory.Where(h => h.DatasetId == dataset.Id).ExecuteDeleteAsync(CancellationToken.None);
            await db.Datasets.Where(d => d.Id == dataset.Id).ExecuteDeleteAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Rollback of dataset {DatabaseName} failed; manual clean-up may be needed", dataset.DatabaseName);
        }
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException?.GetType().GetProperty("SqlState")?.GetValue(ex.InnerException) as string == "23505";
}

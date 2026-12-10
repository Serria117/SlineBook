using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Datasets;
using SlineBook.Domain.Master;
using SlineBook.Domain.TaxCodes;

namespace SlineBook.Application.Datasets;

public sealed record InspectDatasetBackupQuery(Guid CompanyId, string BackupFilePath);

public sealed record DatasetBackupInspection(
    string BackupFilePath,
    long FileSizeBytes,
    DateTimeOffset CreatedAt,
    string CreatedBy,
    string BackupCompanyName,
    string? BackupCompanyTaxCode,
    string OriginalAlias,
    string RegimeCode,
    string RegimeVersion,
    DateOnly AccountingStartDate,
    int FiscalYearStartMonth,
    bool IsTaxCodeMatch,
    string TaxCodeMessage,
    string SuggestedAlias);

public sealed class InspectDatasetBackupHandler(
    IMasterDbContextFactory dbFactory,
    IDatasetBackupService backupService,
    ICurrentSession session,
    IClock clock) : IQueryHandler<InspectDatasetBackupQuery, Result<DatasetBackupInspection>>
{
    public async Task<Result<DatasetBackupInspection>> HandleAsync(InspectDatasetBackupQuery query, CancellationToken cancellationToken = default)
    {
        if (new Authorizer(session).RequireSystemAdmin() is { } forbidden)
        {
            return forbidden;
        }

        if (string.IsNullOrWhiteSpace(query.BackupFilePath) || !File.Exists(query.BackupFilePath))
        {
            return new Error("backup.not_found", AppMessages.BackupFileNotFound);
        }

        DatasetBackupManifest manifest;
        try
        {
            manifest = await backupService.ReadManifestAsync(query.BackupFilePath, verifyChecksum: false, cancellationToken);
        }
        catch (InvalidBackupFileException ex)
        {
            return new Error("backup.invalid", ex.Message);
        }

        await using var db = dbFactory.Create();
        var company = await db.Companies.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == query.CompanyId && c.IsActive, cancellationToken);
        if (company is null)
        {
            return new Error("company.not_found", AppMessages.CompanyNotFound);
        }

        var ownership = DatasetBackupOwnership.Check(manifest.Company, company);
        var existingAliasKeys = new HashSet<string>(
            await db.Datasets.AsNoTracking().Select(d => d.AliasKey).ToListAsync(cancellationToken),
            StringComparer.Ordinal);

        var suggestedAlias = SuggestAvailableAlias(manifest.Dataset.Alias, existingAliasKeys, clock.Now);
        var fileSize = new FileInfo(query.BackupFilePath).Length;

        return Result.Success(new DatasetBackupInspection(
            query.BackupFilePath,
            fileSize,
            manifest.CreatedAt,
            manifest.CreatedBy,
            manifest.Company.Name,
            manifest.Company.TaxCode,
            manifest.Dataset.Alias,
            manifest.Dataset.RegimeCode,
            manifest.Dataset.RegimeVersion,
            manifest.Dataset.AccountingStartDate,
            manifest.Dataset.FiscalYearStartMonth,
            ownership.IsMatch,
            ownership.Message,
            suggestedAlias));
    }

    private static string SuggestAvailableAlias(string originalAlias, HashSet<string> existingAliasKeys, DateTimeOffset now)
    {
        var normalized = Dataset.NormalizeAlias(originalAlias);
        if (!existingAliasKeys.Contains(Dataset.AliasKeyOf(normalized)))
        {
            return normalized;
        }

        var dateSuffix = $"_PH_{now.ToLocalTime():ddMMyyyy}";
        var maxBaseLen = Math.Max(1, Dataset.AliasMaxLength - dateSuffix.Length);
        var basePart = normalized.Length > maxBaseLen ? normalized[..maxBaseLen].TrimEnd() : normalized;
        var candidate = basePart + dateSuffix;
        if (!existingAliasKeys.Contains(Dataset.AliasKeyOf(candidate)))
        {
            return candidate;
        }

        for (var i = 2; i <= 99; i++)
        {
            var numberedSuffix = $"{dateSuffix}_{i:00}";
            var maxLen = Math.Max(1, Dataset.AliasMaxLength - numberedSuffix.Length);
            var prefix = normalized.Length > maxLen ? normalized[..maxLen].TrimEnd() : normalized;
            candidate = prefix + numberedSuffix;
            if (!existingAliasKeys.Contains(Dataset.AliasKeyOf(candidate)))
            {
                return candidate;
            }
        }

        return candidate;
    }
}

public sealed record RestoreDatasetCommand(
    Guid CompanyId,
    string BackupFilePath,
    string? NewAlias,
    Guid? OverwriteDatasetId = null);

public sealed record RestoredDataset(
    Guid DatasetId,
    Guid CompanyId,
    string Alias,
    string DatabaseName,
    bool WasOverwritten);

public sealed class RestoreDatasetHandler(
    IMasterDbContextFactory dbFactory,
    IDatasetDatabaseManager databases,
    IDatasetBackupService backupService,
    ICurrentSession session,
    IClock clock,
    ILogger<RestoreDatasetHandler> logger) : ICommandHandler<RestoreDatasetCommand, Result<RestoredDataset>>
{
    public async Task<Result<RestoredDataset>> HandleAsync(RestoreDatasetCommand command, CancellationToken cancellationToken = default)
    {
        if (new Authorizer(session).RequireSystemAdmin() is { } forbidden)
        {
            return forbidden;
        }

        if (string.IsNullOrWhiteSpace(command.BackupFilePath) || !File.Exists(command.BackupFilePath))
        {
            return new Error("backup.not_found", AppMessages.BackupFileNotFound);
        }

        DatasetBackupManifest manifest;
        try
        {
            manifest = await backupService.ReadManifestAsync(command.BackupFilePath, verifyChecksum: true, cancellationToken);
        }
        catch (InvalidBackupFileException ex)
        {
            return new Error("backup.invalid", ex.Message);
        }

        Company company;
        await using (var db = dbFactory.Create())
        {
            var foundCompany = await db.Companies.AsNoTracking()
                .SingleOrDefaultAsync(c => c.Id == command.CompanyId && c.IsActive, cancellationToken);
            if (foundCompany is null)
            {
                return new Error("company.not_found", AppMessages.CompanyNotFound);
            }

            company = foundCompany;
        }

        var ownership = DatasetBackupOwnership.Check(manifest.Company, company);
        if (!ownership.IsMatch)
        {
            return new Error("dataset.taxcode_mismatch", ownership.Message);
        }

        if (!await databases.CanCreateDatabasesAsync(cancellationToken))
        {
            return new Error("dataset.no_createdb", AppMessages.NoCreateDbPermission);
        }

        return command.OverwriteDatasetId is { } targetDatasetId
            ? await RestoreOverwriteAsync(company, targetDatasetId, manifest, command.BackupFilePath, cancellationToken)
            : await RestoreAsNewAsync(company, command.NewAlias, manifest, command.BackupFilePath, cancellationToken);
    }

    private async Task<Result<RestoredDataset>> RestoreAsNewAsync(
        Company company,
        string? newAlias,
        DatasetBackupManifest manifest,
        string backupFilePath,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(newAlias))
        {
            return Error.Validation(AppMessages.AliasRequired);
        }

        var trimmedAlias = newAlias.Trim();
        if (trimmedAlias.Length > Dataset.AliasMaxLength)
        {
            return Error.Validation(AppMessages.AliasTooLong);
        }

        var alias = Dataset.NormalizeAlias(trimmedAlias);
        var aliasKey = Dataset.AliasKeyOf(alias);
        var actor = session.User!.UserName;

        Dataset dataset;
        await using (var db = dbFactory.Create())
        {
            if (await db.Datasets.AnyAsync(d => d.AliasKey == aliasKey, cancellationToken))
            {
                return new Error("dataset.alias_taken", AppMessages.AliasTaken);
            }

            var taken = new HashSet<string>(await databases.ListDatabaseNamesAsync(cancellationToken), StringComparer.Ordinal);
            taken.UnionWith(await db.Datasets.Select(d => d.DatabaseName).ToListAsync(cancellationToken));
            var companyTaxCode = company.TaxCode is null ? null : TaxCode.Parse(company.TaxCode);
            var databaseName = DatabaseNaming.NextAvailable(companyTaxCode, taken);

            dataset = new Dataset(
                company.Id,
                alias,
                databaseName,
                manifest.Dataset.RegimeCode,
                manifest.Dataset.RegimeVersion,
                manifest.Dataset.AccountingStartDate,
                manifest.Dataset.FiscalYearStartMonth)
            {
                CreatedAt = clock.Now,
                CreatedBy = actor,
            };
            dataset.SetBusinessSummary(manifest.Dataset.Sectors, manifest.Dataset.VatMethod);
            db.Datasets.Add(dataset);

            AddHistoryRows(db, dataset.Id, manifest.Dataset);

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                return new Error("dataset.alias_taken", AppMessages.AliasTaken);
            }
        }

        var createdDb = false;
        try
        {
            await databases.CreateDatabaseAsync(dataset.DatabaseName, cancellationToken);
            createdDb = true;
            await backupService.RestoreDumpAsync(backupFilePath, dataset.DatabaseName, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Restore into new dataset {DatabaseName} failed; rolling back", dataset.DatabaseName);
            await RollbackNewAsync(dataset, createdDb);
            return MapRestoreException(ex);
        }

        await using (var db = dbFactory.Create())
        {
            var saved = await db.Datasets.SingleAsync(d => d.Id == dataset.Id, cancellationToken);
            saved.MarkReady();
            saved.UpdatedAt = clock.Now;
            saved.UpdatedBy = actor;
            await db.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation("Restored backup into new dataset {Alias} ({DatabaseName})", dataset.Alias, dataset.DatabaseName);
        return Result.Success(new RestoredDataset(dataset.Id, company.Id, dataset.Alias, dataset.DatabaseName, WasOverwritten: false));
    }

    private async Task<Result<RestoredDataset>> RestoreOverwriteAsync(
        Company company,
        Guid targetDatasetId,
        DatasetBackupManifest manifest,
        string backupFilePath,
        CancellationToken cancellationToken)
    {
        Dataset target;
        await using (var db = dbFactory.Create())
        {
            var found = await db.Datasets.AsNoTracking()
                .SingleOrDefaultAsync(d => d.Id == targetDatasetId && d.CompanyId == company.Id, cancellationToken);
            if (found is null)
            {
                return new Error("dataset.not_found", AppMessages.RestoreTargetDatasetNotFound);
            }

            target = found;
        }

        var existingNames = await databases.ListDatabaseNamesAsync(cancellationToken);
        var stagingDb = DatabaseNaming.NextStagingName(existingNames);
        var stagingCreated = false;

        try
        {
            await databases.CreateDatabaseAsync(stagingDb, cancellationToken);
            stagingCreated = true;
            await backupService.RestoreDumpAsync(backupFilePath, stagingDb, cancellationToken);
            await databases.ReplaceDatabaseAsync(stagingDb, target.DatabaseName, cancellationToken);
            stagingCreated = false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Restore overwrite into {DatabaseName} failed", target.DatabaseName);
            if (stagingCreated)
            {
                try
                {
                    await databases.DropDatabaseAsync(stagingDb, CancellationToken.None);
                }
                catch (Exception dropEx)
                {
                    logger.LogWarning(dropEx, "Failed to clean up staging database {StagingDb}", stagingDb);
                }
            }

            return MapRestoreException(ex);
        }

        var actor = session.User!.UserName;
        await using (var db = dbFactory.Create())
        {
            var saved = await db.Datasets.SingleAsync(d => d.Id == target.Id, cancellationToken);
            saved.ApplyRestoredMetadata(
                manifest.Dataset.RegimeCode,
                manifest.Dataset.RegimeVersion,
                manifest.Dataset.AccountingStartDate,
                manifest.Dataset.FiscalYearStartMonth,
                manifest.Dataset.Sectors,
                manifest.Dataset.VatMethod);
            saved.UpdatedAt = clock.Now;
            saved.UpdatedBy = actor;

            await db.DatasetRegimeHistory.Where(h => h.DatasetId == saved.Id).ExecuteDeleteAsync(cancellationToken);
            AddHistoryRows(db, saved.Id, manifest.Dataset);
            await db.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation("Restored backup overwriting dataset {Alias} ({DatabaseName})", target.Alias, target.DatabaseName);
        return Result.Success(new RestoredDataset(target.Id, company.Id, target.Alias, target.DatabaseName, WasOverwritten: true));
    }

    private static void AddHistoryRows(IMasterDbContext db, Guid datasetId, BackupDatasetInfo info)
    {
        if (info.RegimeHistory.Count > 0)
        {
            foreach (var h in info.RegimeHistory)
            {
                db.DatasetRegimeHistory.Add(new DatasetRegimeHistory(datasetId, h.RegimeCode, h.RegimeVersion, h.FromDate, h.ToDate));
            }
        }
        else
        {
            db.DatasetRegimeHistory.Add(new DatasetRegimeHistory(datasetId, info.RegimeCode, info.RegimeVersion, info.AccountingStartDate, null));
        }
    }

    private async Task RollbackNewAsync(Dataset dataset, bool databaseCreated)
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
            logger.LogError(ex, "Rollback of restored dataset {DatabaseName} failed", dataset.DatabaseName);
        }
    }

    private static Error MapRestoreException(Exception ex) => ex switch
    {
        PostgresToolNotFoundException toolEx => new Error("restore.tool_missing", string.Format(CultureInfo.CurrentCulture, AppMessages.PostgresToolsNotFound, toolEx.ToolName)),
        MissingCreateDbPermissionException => new Error("dataset.no_createdb", AppMessages.NoCreateDbPermission),
        InvalidBackupFileException invalidEx => new Error("backup.invalid", invalidEx.Message),
        _ => new Error("restore.failed", string.Format(CultureInfo.CurrentCulture, AppMessages.RestoreFailed, ex.Message)),
    };

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException?.GetType().GetProperty("SqlState")?.GetValue(ex.InnerException) as string == "23505";
}

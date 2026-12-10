using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Master;

namespace SlineBook.Application.Datasets;

public sealed record BackupDatasetCommand(Guid DatasetId, string DestinationPath);

public sealed record BackupDatasetResult(string Alias, string FilePath, long FileSizeBytes);

public sealed class BackupDatasetHandler(
    IMasterDbContextFactory dbFactory,
    IDatasetBackupService backupService,
    ICurrentSession session,
    IClock clock,
    ILogger<BackupDatasetHandler> logger) : ICommandHandler<BackupDatasetCommand, Result<BackupDatasetResult>>
{
    public async Task<Result<BackupDatasetResult>> HandleAsync(BackupDatasetCommand command, CancellationToken cancellationToken = default)
    {
        if (new Authorizer(session).RequireSystemAdmin() is { } forbidden)
        {
            return forbidden;
        }

        if (string.IsNullOrWhiteSpace(command.DestinationPath))
        {
            return Error.Validation(AppMessages.BackupDestinationRequired);
        }

        Dataset dataset;
        Company company;
        IReadOnlyList<BackupRegimeHistoryEntry> history;

        await using (var db = dbFactory.Create())
        {
            var row = await (
                from d in db.Datasets.AsNoTracking()
                join c in db.Companies.AsNoTracking() on d.CompanyId equals c.Id
                where d.Id == command.DatasetId
                select new { Dataset = d, Company = c })
                .SingleOrDefaultAsync(cancellationToken);

            if (row is null)
            {
                return new Error("dataset.not_found", AppMessages.DatasetNotFound);
            }

            if (row.Dataset.Status != DatasetStatus.Ready)
            {
                return new Error("dataset.not_ready", AppMessages.BackupDatasetNotReady);
            }

            dataset = row.Dataset;
            company = row.Company;

            history = await db.DatasetRegimeHistory
                .AsNoTracking()
                .Where(h => h.DatasetId == dataset.Id)
                .OrderBy(h => h.FromDate)
                .Select(h => new BackupRegimeHistoryEntry(h.RegimeCode, h.RegimeVersion, h.FromDate, h.ToDate))
                .ToListAsync(cancellationToken);
        }

        var manifest = new DatasetBackupManifest(
            FormatVersion: 1,
            AppVersion: string.Empty,
            CreatedAt: clock.Now,
            CreatedBy: session.User!.UserName,
            Company: new BackupCompanyInfo(company.Id, company.Name, company.TaxCode),
            Dataset: new BackupDatasetInfo(
                dataset.Id,
                dataset.Alias,
                dataset.DatabaseName,
                dataset.RegimeCode,
                dataset.RegimeVersion,
                dataset.AccountingStartDate,
                dataset.FiscalYearStartMonth,
                dataset.Sectors,
                dataset.VatMethod,
                history),
            DumpFormat: "pg_custom",
            DumpSha256: null);

        try
        {
            var size = await backupService.CreateBackupAsync(dataset.DatabaseName, manifest, command.DestinationPath, cancellationToken);
            logger.LogInformation("Backed up dataset {Alias} ({DatabaseName}) to {Path}", dataset.Alias, dataset.DatabaseName, command.DestinationPath);
            return Result.Success(new BackupDatasetResult(dataset.Alias, command.DestinationPath, size));
        }
        catch (PostgresToolNotFoundException ex)
        {
            logger.LogError(ex, "PostgreSQL backup tool missing: {Tool}", ex.ToolName);
            return new Error("backup.tool_missing", string.Format(CultureInfo.CurrentCulture, AppMessages.PostgresToolsNotFound, ex.ToolName));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Backup of dataset {DatasetId} ({DatabaseName}) failed", dataset.Id, dataset.DatabaseName);
            return new Error("backup.failed", string.Format(CultureInfo.CurrentCulture, AppMessages.BackupFailed, ex.Message));
        }
    }
}

/// <summary>Builds standardized backup file names: <c>MST_alias_timestamp.slinebak</c>.</summary>
public static class DatasetBackupFileName
{
    public static string Build(string? taxCode, string datasetAlias, DateTimeOffset timestamp)
    {
        var taxPart = string.IsNullOrWhiteSpace(taxCode) ? "NO_MST" : Sanitize(taxCode.Trim());
        var aliasPart = Sanitize(datasetAlias.Trim());
        var stamp = timestamp.ToLocalTime().ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        return $"{taxPart}_{aliasPart}_{stamp}.slinebak";
    }

    private static string Sanitize(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(value.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
    }
}

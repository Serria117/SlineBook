using SlineBook.Domain.Policies;

namespace SlineBook.Application.Persistence;

public sealed record BackupCompanyInfo(Guid CompanyId, string Name, string? TaxCode);

public sealed record BackupRegimeHistoryEntry(
    string RegimeCode,
    string RegimeVersion,
    DateOnly FromDate,
    DateOnly? ToDate);

public sealed record BackupDatasetInfo(
    Guid DatasetId,
    string Alias,
    string DatabaseName,
    string RegimeCode,
    string RegimeVersion,
    DateOnly AccountingStartDate,
    int FiscalYearStartMonth,
    BusinessSector Sectors,
    VatMethod VatMethod,
    IReadOnlyList<BackupRegimeHistoryEntry> RegimeHistory);

public sealed record DatasetBackupManifest(
    int FormatVersion,
    string AppVersion,
    DateTimeOffset CreatedAt,
    string CreatedBy,
    BackupCompanyInfo Company,
    BackupDatasetInfo Dataset,
    string DumpFormat,
    string? DumpSha256);

public sealed class PostgresToolNotFoundException(string toolName)
    : Exception($"PostgreSQL tool '{toolName}' was not found.")
{
    public string ToolName { get; } = toolName;
}

public sealed class InvalidBackupFileException : Exception
{
    public InvalidBackupFileException(string message)
        : base(message)
    {
    }

    public InvalidBackupFileException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Creates, inspects, and restores self-contained dataset backup packages (.slinebak).</summary>
public interface IDatasetBackupService
{
    /// <summary>Dumps <paramref name="databaseName"/> and writes the .slinebak archive to <paramref name="destinationPath"/>.</summary>
    Task<long> CreateBackupAsync(
        string databaseName,
        DatasetBackupManifest manifest,
        string destinationPath,
        CancellationToken cancellationToken = default);

    /// <summary>Reads and validates the manifest inside <paramref name="backupFilePath"/>.</summary>
    Task<DatasetBackupManifest> ReadManifestAsync(
        string backupFilePath,
        bool verifyChecksum = false,
        CancellationToken cancellationToken = default);

    /// <summary>Restores the database dump from <paramref name="backupFilePath"/> into <paramref name="targetDatabaseName"/>.</summary>
    Task RestoreDumpAsync(
        string backupFilePath,
        string targetDatabaseName,
        CancellationToken cancellationToken = default);
}

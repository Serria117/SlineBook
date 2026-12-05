using SlineBook.Domain.Datasets;

namespace SlineBook.Application.Datasets;

/// <summary>Everything a tab needs to know about the dataset it works on.</summary>
public sealed record DatasetSession(
    Guid DatasetId,
    string Alias,
    string DatabaseName,
    Guid CompanyId,
    string CompanyName,
    string? TaxCode,
    string RegimeCode,
    string RegimeVersion,
    DateOnly AccountingStartDate,
    FiscalYear FiscalYear,
    IReadOnlySet<string> Permissions)
{
    /// <summary>Business sectors (lĩnh vực hoạt động); the shell shows modules by sector.</summary>
    public Domain.Policies.BusinessSector Sectors { get; init; } = Domain.Policies.BusinessSector.Trade;

    public int FiscalYearStartMonth { get; init; } = 1;
}

/// <summary>
/// Dataset context of one tab (scoped: each tab has its own DI scope, brief §4.4).
/// Replaces the brief's <c>ICompanyContext</c>, since a company can own several datasets.
/// </summary>
public interface IDatasetContext
{
    DatasetSession? Session { get; }

    bool IsOpen { get; }

    /// <summary>Connection string of the dataset database. Never log it.</summary>
    string ConnectionString { get; }

    void Open(DatasetSession session);
}

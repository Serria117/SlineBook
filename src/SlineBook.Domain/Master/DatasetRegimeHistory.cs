using SlineBook.Domain.Common;

namespace SlineBook.Domain.Master;

/// <summary>
/// Which regime a dataset uses over a period. Periods are set by the user and are not checked against the
/// legal effective dates of the circulars (decision 2026-12-05). <see cref="ToDate"/> null = open-ended.
/// </summary>
public sealed class DatasetRegimeHistory : Entity
{
    private DatasetRegimeHistory()
    {
    }

    public DatasetRegimeHistory(Guid datasetId, string regimeCode, string regimeVersion, DateOnly fromDate, DateOnly? toDate)
    {
        if (toDate is not null && toDate < fromDate)
        {
            throw new DomainException("regime_history.invalid_range", "ToDate must not be earlier than FromDate.");
        }

        DatasetId = datasetId;
        RegimeCode = regimeCode;
        RegimeVersion = regimeVersion;
        FromDate = fromDate;
        ToDate = toDate;
    }

    public Guid DatasetId { get; private set; }

    public string RegimeCode { get; private set; } = string.Empty;

    public string RegimeVersion { get; private set; } = string.Empty;

    public DateOnly FromDate { get; private set; }

    public DateOnly? ToDate { get; private set; }

    public bool Covers(DateOnly date) => date >= FromDate && (ToDate is null || date <= ToDate);
}

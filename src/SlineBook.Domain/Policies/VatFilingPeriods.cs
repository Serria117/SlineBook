namespace SlineBook.Domain.Policies;

/// <summary>Derives the VAT filing period of a date from the dataset's filing-period policy (ADR-044).</summary>
public static class VatFilingPeriods
{
    /// <summary>First day of the month (monthly filers) or calendar quarter (quarterly filers) that contains <paramref name="date"/>.</summary>
    public static DateOnly StartOf(DateOnly date, VatFilingPeriod period) => period switch
    {
        VatFilingPeriod.Monthly => new DateOnly(date.Year, date.Month, 1),
        VatFilingPeriod.Quarterly => new DateOnly(date.Year, ((date.Month - 1) / 3 * 3) + 1, 1),
        _ => throw new ArgumentOutOfRangeException(nameof(period), period, null),
    };
}

namespace SlineBook.Domain.Datasets;

/// <summary>
/// The working period is one fiscal year (decision 2026-12-05): entries are made continuously within the year,
/// and dates on or before the dataset's lock date are closed.
/// </summary>
public readonly record struct FiscalYear(int Year, int StartMonth)
{
    public DateOnly Start => new(Year, StartMonth, 1);

    public DateOnly End => Start.AddYears(1).AddDays(-1);

    public bool Contains(DateOnly date) => date >= Start && date <= End;

    /// <summary>Fiscal year that contains <paramref name="date"/>. A year is named after the calendar year it starts in.</summary>
    public static FiscalYear Containing(DateOnly date, int startMonth)
    {
        if (startMonth is < 1 or > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(startMonth));
        }

        var year = date.Month >= startMonth ? date.Year : date.Year - 1;
        return new FiscalYear(year, startMonth);
    }
}

/// <summary>Rules about which dates can still receive vouchers.</summary>
public static class PostingDateRules
{
    /// <summary>
    /// A date is open when it is on/after the accounting start date and after the lock date (if any).
    /// </summary>
    public static bool IsOpen(DateOnly date, DateOnly accountingStartDate, DateOnly? lockDate) =>
        date >= accountingStartDate && (lockDate is null || date > lockDate);
}

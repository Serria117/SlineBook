using SlineBook.Domain.Common;

namespace SlineBook.Domain.EInvoices;

/// <summary>How a fetch from the e-invoice portal ended.</summary>
public enum PortalFetchOutcome
{
    Running = 0,
    Succeeded = 1,
    Partial = 2,
    Failed = 3,
    Canceled = 4,
}

/// <summary>
/// One attempt to pull invoices from the portal, kept as history: which period, how much came back and how it ended.
/// The row is written when the fetch starts and closed when it finishes, so a run that crashed still leaves a trace
/// (ADR-062).
/// </summary>
public sealed class PortalFetchRun : Entity
{
    public const int ErrorMaxLength = 2000;

    private PortalFetchRun()
    {
    }

    public PortalFetchRun(DateOnly fromDate, DateOnly toDate, bool includePurchase, bool includeSold, DateTimeOffset startedAt, bool isRetry = false)
    {
        IsRetry = isRetry;
        FromDate = fromDate;
        ToDate = toDate;
        IncludePurchase = includePurchase;
        IncludeSold = includeSold;
        StartedAt = startedAt;
    }

    /// <summary>True when the run only took invoices left over from an earlier one, not a fresh list.</summary>
    public bool IsRetry { get; private set; }

    public DateOnly FromDate { get; private set; }

    public DateOnly ToDate { get; private set; }

    public bool IncludePurchase { get; private set; }

    public bool IncludeSold { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    public PortalFetchOutcome Outcome { get; private set; } = PortalFetchOutcome.Running;

    /// <summary>Invoices the portal returned for the period.</summary>
    public int Queried { get; private set; }

    /// <summary>Invoices this run put in the inbox.</summary>
    public int Imported { get; private set; }

    /// <summary>Invoices that were already in the inbox.</summary>
    public int Duplicates { get; private set; }

    /// <summary>Invoices the reader refused, with the reason in <see cref="Error"/> when it is a whole-run failure.</summary>
    public int Rejected { get; private set; }

    public string? Error { get; private set; }

    public void Finish(
        PortalFetchOutcome outcome,
        int queried,
        int imported,
        int duplicates,
        int rejected,
        string? error,
        DateTimeOffset finishedAt)
    {
        Outcome = outcome;
        Queried = queried;
        Imported = imported;
        Duplicates = duplicates;
        Rejected = rejected;
        Error = string.IsNullOrWhiteSpace(error) ? null : EInvoice.Cut(error, ErrorMaxLength);
        FinishedAt = finishedAt;
    }
}

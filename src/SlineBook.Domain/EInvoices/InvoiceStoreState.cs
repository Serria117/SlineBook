using SlineBook.Domain.Common;

namespace SlineBook.Domain.EInvoices;

/// <summary>
/// How far this dataset has read one SLINE invoice store for one tax code (ADR-076). Saved in the same transaction as
/// the invoices of each page, so the cursor never runs ahead of the data.
/// </summary>
public sealed class InvoiceStoreState : AuditableEntity
{
    public const int ServerUrlMaxLength = 500;
    public const int ErrorMaxLength = 500;

    private InvoiceStoreState()
    {
    }

    public InvoiceStoreState(string serverUrl, string ownerMst, DateOnly accountingStartDate)
    {
        ServerUrl = serverUrl;
        OwnerMst = ownerMst;
        AccountingStartDate = accountingStartDate;
    }

    public string ServerUrl { get; private set; } = string.Empty;

    public string OwnerMst { get; private set; } = string.Empty;

    /// <summary>The store's cursor: everything up to it has been applied.</summary>
    public long NextSeq { get; private set; }

    /// <summary>The accounting start date the pages were read with; an earlier one means reading again from 0.</summary>
    public DateOnly AccountingStartDate { get; private set; }

    /// <summary>The last time every page was read.</summary>
    public DateTimeOffset? LastSyncedAt { get; private set; }

    public string? LastError { get; private set; }

    /// <summary>One page has been applied; <paramref name="completedAt"/> is given with the last one.</summary>
    public void Advance(long nextSeq, DateOnly accountingStartDate, DateTimeOffset? completedAt)
    {
        NextSeq = nextSeq;
        AccountingStartDate = accountingStartDate;
        if (completedAt is { } at)
        {
            LastSyncedAt = at;
            LastError = null;
        }
    }

    public void Fail(string error) => LastError = error.Length <= ErrorMaxLength ? error : error[..ErrorMaxLength];
}

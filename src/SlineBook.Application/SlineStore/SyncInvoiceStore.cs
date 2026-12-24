using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.EInvoices;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.EInvoices;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.SlineStore;

/// <summary>Reads what changed in the SLINE invoice store into the inbox. <paramref name="FromStart"/> reads all again.</summary>
public sealed record SyncInvoiceStoreCommand(bool FromStart = false, IProgress<SyncInvoiceStoreProgress>? Progress = null);

/// <param name="Pages">Pages applied so far.</param>
/// <param name="Invoices">Invoices received in them.</param>
public sealed record SyncInvoiceStoreProgress(int Pages, int Invoices, bool CheckingCoverage);

/// <param name="MissingDetail">Invoices the store has no usable detail for.</param>
/// <param name="DeletedOnStore">Invoices newly labelled as deleted on the store.</param>
/// <param name="BadKeys">Store keys that could not be taken apart.</param>
/// <param name="MissingPurchaseDays">Days no download from the tax portal has covered yet.</param>
/// <param name="FailedDetails">Invoices whose detail the store failed to download.</param>
/// <param name="Warning">The sync completed, but something could not be checked.</param>
/// <param name="Error">Why the sync stopped early; the counts are those of the pages kept.</param>
public sealed record SyncInvoiceStoreResult(
    int AddedPurchases,
    int AddedSales,
    int Updated,
    int Duplicates,
    int SkippedBeforeStart,
    int MissingDetail,
    int DeletedOnStore,
    IReadOnlyList<RejectedEInvoice> Rejected,
    IReadOnlyList<string> BadKeys,
    IReadOnlyList<DateOnly> MissingPurchaseDays,
    IReadOnlyList<DateOnly> MissingSaleDays,
    int FailedDetails,
    string? Warning,
    string? Error);

/// <summary>
/// The sync of ADR-076: page by page from the dataset's cursor, each page saved together with the cursor, by the same
/// rules as a file import. Nothing is posted and nothing is deleted.
/// </summary>
public sealed class SyncInvoiceStoreHandler(
    IDatasetDbContextFactory dbFactory,
    IDatasetContext dataset,
    Authorizer authorizer,
    ISlineConnectionStore store,
    ISlineInvoiceStoreClient client,
    IEInvoiceReader reader)
    : ICommandHandler<SyncInvoiceStoreCommand, Result<SyncInvoiceStoreResult>>
{
    public const int PageSize = 100;

    /// <summary>The longest range the coverage call accepts.</summary>
    private const int CoverageDays = 1100;

    private static readonly EInvoiceImportOptions ImportOptions = new(KeepExistingPortalJson: true);

    private sealed class Totals
    {
        public int Pages;
        public int Received;
        public int AddedPurchases;
        public int AddedSales;
        public int Updated;
        public int Duplicates;
        public int Skipped;
        public int MissingDetail;
        public int Deleted;
        public List<RejectedEInvoice> Rejected { get; } = [];

        public List<string> BadKeys { get; } = [];
    }

    private sealed record Sync(SlineConnection Connection, string OwnerMst, string StoreOwnerMst, DateOnly Start);

    public async Task<Result<SyncInvoiceStoreResult>> HandleAsync(
        SyncInvoiceStoreCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherCreate) is { } forbidden)
        {
            return forbidden;
        }

        var taxCode = EInvoice.NormalizeTaxCode(dataset.Session?.TaxCode);
        if (taxCode.Length == 0)
        {
            return new Error("einvoice.company_tax_code", EInvoiceTexts.CompanyTaxCodeMissing);
        }

        if (await store.FindAsync(cancellationToken) is not { } connection)
        {
            return new Error("sline.not_configured", SlineStoreTexts.NotConfigured);
        }

        if (connection.ApiKey is null)
        {
            return new Error("sline.key_required", SlineStoreTexts.KeyRequired);
        }

        var start = dataset.Session!.AccountingStartDate;
        var totals = new Totals();
        var coverage = new StoreCoverage([], [], 0);
        string? warning = null;
        string? error = null;
        try
        {
            // The store knows the company by its own spelling of the tax code.
            var account = await client.MeAsync(connection, cancellationToken);
            var sync = new Sync(connection, taxCode, SlineTaxCodes.Find(account, taxCode)?.TaxId ?? taxCode, start);
            await ReadPagesAsync(sync, command, totals, cancellationToken);

            command.Progress?.Report(new SyncInvoiceStoreProgress(totals.Pages, totals.Received, true));
            try
            {
                coverage = await CoverageAsync(sync, cancellationToken);
            }
            catch (SlineStoreException ex)
            {
                warning = SlineStoreTexts.CoverageFailed(ex.Message);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                warning = SlineStoreTexts.CoverageFailed(SlineStoreTexts.Cancelled);
            }
        }
        catch (SlineStoreException ex)
        {
            error = ex.Message;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            error = SlineStoreTexts.Cancelled;
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || DbErrors.IsUniqueViolation(ex))
        {
            error = EInvoiceTexts.ImportedElsewhere;
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException)
        {
            error = SlineStoreTexts.SaveFailed;
        }

        if (error is not null)
        {
            await RememberErrorAsync(connection.ServerUrl, taxCode, start, error);
        }

        return Result.Success(new SyncInvoiceStoreResult(
            totals.AddedPurchases, totals.AddedSales, totals.Updated, totals.Duplicates, totals.Skipped,
            totals.MissingDetail, totals.Deleted, totals.Rejected, totals.BadKeys,
            coverage.MissingPurchaseDates, coverage.MissingSaleDates, coverage.FailedDetailCount, warning, error));
    }

    private async Task ReadPagesAsync(Sync sync, SyncInvoiceStoreCommand command, Totals totals, CancellationToken cancellationToken)
    {
        long since;
        await using (var db = dbFactory.Create())
        {
            var state = await FindStateAsync(db, sync.Connection.ServerUrl, sync.OwnerMst, cancellationToken);

            // An accounting start moved earlier brings in invoices that were skipped before.
            since = command.FromStart || state is null || sync.Start < state.AccountingStartDate ? 0 : state.NextSeq;
        }

        while (true)
        {
            var page = await client.ChangesAsync(sync.Connection, sync.StoreOwnerMst, since, PageSize, cancellationToken);
            if (page.HasMore && page.NextSeq <= since)
            {
                throw new SlineStoreException("sline.cursor", SlineStoreTexts.CursorStuck);
            }

            since = Math.Max(since, page.NextSeq);
            await ApplyPageAsync(sync, page, since, totals, cancellationToken);
            command.Progress?.Report(new SyncInvoiceStoreProgress(totals.Pages, totals.Received, false));
            if (!page.HasMore)
            {
                return;
            }
        }
    }

    /// <summary>One page and the cursor after it, in one transaction; the totals count it only once saved.</summary>
    private async Task ApplyPageAsync(Sync sync, StoreChangesPage page, long nextSeq, Totals totals, CancellationToken cancellationToken)
    {
        await using var db = dbFactory.Create();
        var state = await FindStateAsync(db, sync.Connection.ServerUrl, sync.OwnerMst, cancellationToken);
        if (state is null)
        {
            state = new InvoiceStoreState(sync.Connection.ServerUrl, sync.OwnerMst, sync.Start);
            db.InvoiceStoreStates.Add(state);
        }

        // Deletions go first: an invoice that is also in this page is live, and the import clears the label below.
        var badKeys = new List<string>();
        var deleted = await MarkDeletedAsync(db, page.DeletedKeys, badKeys, cancellationToken);

        var mapper = new StoreInvoiceMapper(reader);
        var sources = new List<ReadEInvoice>();
        var skipped = 0;
        foreach (var record in page.Invoices)
        {
            if (StoreInvoiceMapper.TryDate(record.InvoiceDate, out var date) && date < sync.Start)
            {
                skipped++;
                continue;
            }

            sources.Add(mapper.Map(record, page.Relations));
        }

        var outcome = await EInvoiceImporter.ImportAsync(db, sync.OwnerMst, sources, ImportOptions, cancellationToken);
        foreach (var row in outcome.Rows.Values)
        {
            row.ClearStoreDeletion();
        }

        await ApplyRelationsAsync(db, page, cancellationToken);
        state.Advance(nextSeq, sync.Start, page.HasMore ? null : DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(cancellationToken);

        totals.Pages++;
        totals.Received += page.Invoices.Count;
        totals.AddedSales += outcome.Added.Count(x => x.Direction == EInvoiceDirection.Sale);
        totals.AddedPurchases += outcome.Added.Count(x => x.Direction == EInvoiceDirection.Purchase);
        totals.Updated += outcome.Updated;
        totals.Duplicates += outcome.Duplicates;
        totals.Skipped += skipped;
        totals.MissingDetail += outcome.Rows.Count(x => x.Key.Kind == EInvoiceSourceKind.Spreadsheet
            && x.Value.Issues.HasFlag(EInvoiceIssues.MissingDetail));
        totals.Deleted += deleted;
        totals.Rejected.AddRange(outcome.Rejected);
        totals.BadKeys.AddRange(badKeys);
    }

    private static Task<InvoiceStoreState?> FindStateAsync(
        IDatasetDbContext db, string serverUrl, string ownerMst, CancellationToken cancellationToken) =>
        db.InvoiceStoreStates.SingleOrDefaultAsync(x => x.ServerUrl == serverUrl && x.OwnerMst == ownerMst, cancellationToken);

    private static async Task<int> MarkDeletedAsync(
        IDatasetDbContext db, IReadOnlyList<StoreDeletedKey> deletedKeys, List<string> badKeys, CancellationToken cancellationToken)
    {
        var keys = new List<(StoreInvoiceKey Key, DateTimeOffset At)>();
        foreach (var deleted in deletedKeys)
        {
            if (StoreInvoiceKey.TryParse(deleted.Key) is { } key)
            {
                keys.Add((key, deleted.DeletedAt));
            }
            else
            {
                badKeys.Add(deleted.Key);
            }
        }

        if (keys.Count == 0)
        {
            return 0;
        }

        var numbers = keys.Select(k => k.Key.InvoiceNo).Distinct().ToList();
        var candidates = await db.EInvoices.Where(x => numbers.Contains(x.InvoiceNo)).ToListAsync(cancellationToken);
        var marked = 0;
        foreach (var (key, at) in keys)
        {
            foreach (var invoice in candidates.Where(x => x.StoreDeletedAt is null && key.Matches(x)))
            {
                invoice.MarkStoreDeleted(at);
                marked++;
            }
        }

        return marked;
    }

    /// <summary>
    /// Relations of invoices that are not in this page: the invoice was read earlier, and its relation changed or was
    /// cut into another page. Relations of invoices SlineBook does not have are ignored.
    /// </summary>
    private static async Task ApplyRelationsAsync(IDatasetDbContext db, StoreChangesPage page, CancellationToken cancellationToken)
    {
        var inPage = page.Invoices.Select(x => x.Key).ToHashSet();
        var relations = page.Relations
            .Where(r => !inPage.Contains(r.SourceInvoiceKey))
            .Select(r => (Source: StoreInvoiceKey.TryParse(r.SourceInvoiceKey), Related: StoreInvoiceMapper.Related(r)))
            .Where(r => r.Source is not null && r.Related is not null)
            .Select(r => (Source: r.Source!, Related: r.Related!))
            .ToList();
        if (relations.Count == 0)
        {
            return;
        }

        var numbers = relations
            .SelectMany(r => new[] { r.Source.InvoiceNo, EInvoice.NormalizeInvoiceNo(r.Related.InvoiceNo) })
            .Distinct()
            .ToList();
        await db.EInvoices.Where(x => numbers.Contains(x.InvoiceNo)).LoadAsync(cancellationToken);

        foreach (var (source, related) in relations)
        {
            // Local also holds what this page adds and leaves out what it removes.
            if (db.EInvoices.Local.FirstOrDefault(source.Matches) is not { } invoice)
            {
                continue;
            }

            invoice.ApplyRelation(related);
            if (related.Relation == EInvoiceRelation.Replacement)
            {
                var target = source with
                {
                    TemplateCode = related.TemplateCode ?? invoice.TemplateCode,
                    Series = (related.Series ?? invoice.Series).ToUpperInvariant(),
                    InvoiceNo = EInvoice.NormalizeInvoiceNo(related.InvoiceNo),
                };
                db.EInvoices.Local.FirstOrDefault(target.Matches)?.MarkReplaced();
            }
        }
    }

    private async Task<StoreCoverage> CoverageAsync(Sync sync, CancellationToken cancellationToken)
    {
        var purchases = new SortedSet<DateOnly>();
        var sales = new SortedSet<DateOnly>();
        var failed = 0;
        var today = DateOnly.FromDateTime(DateTime.Today);
        for (var from = sync.Start; from <= today; from = from.AddDays(CoverageDays))
        {
            var last = from.AddDays(CoverageDays - 1);
            var part = await client.CoverageAsync(
                sync.Connection, sync.StoreOwnerMst, from, last < today ? last : today, cancellationToken);
            purchases.UnionWith(part.MissingPurchaseDates);
            sales.UnionWith(part.MissingSaleDates);
            failed += part.FailedDetailCount;
        }

        return new StoreCoverage(purchases.ToList(), sales.ToList(), failed);
    }

    /// <summary>Kept for the inbox to show; failing to keep it must not hide the result.</summary>
    private async Task RememberErrorAsync(string serverUrl, string ownerMst, DateOnly start, string error)
    {
        try
        {
            await using var db = dbFactory.Create();
            var state = await FindStateAsync(db, serverUrl, ownerMst, CancellationToken.None);
            if (state is null)
            {
                state = new InvoiceStoreState(serverUrl, ownerMst, start);
                db.InvoiceStoreStates.Add(state);
            }

            state.Fail(error);
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException)
        {
            // The result already carries the error.
        }
    }
}

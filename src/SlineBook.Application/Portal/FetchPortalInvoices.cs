using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.EInvoices;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.EInvoices;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Portal;

/// <summary>
/// Fetches one period from the e-invoice portal into the inbox; nothing is posted. <paramref name="Retry"/> carries
/// the invoices that failed last time, so they are fetched again without listing the portal once more.
/// </summary>
public sealed record FetchPortalInvoicesCommand(
    DateOnly From,
    DateOnly To,
    bool IncludePurchase = true,
    bool IncludeSold = true,
    PortalListGroups Groups = PortalListGroups.All,
    bool DownloadOriginalXml = true,
    IReadOnlyList<PortalFetchFailure>? Retry = null,
    ICaptchaAnswerPrompter? Prompter = null,
    IProgress<PortalFetchProgress>? Progress = null);

public enum PortalFetchStage
{
    SigningIn = 1,
    Listing = 2,
    Downloading = 3,
    Importing = 4,
}

/// <summary>What the run is doing now; <paramref name="Current"/> is the invoice being downloaded, if any.</summary>
public sealed record PortalFetchProgress(
    PortalFetchStage Stage,
    string Detail,
    int Done = 0,
    int Total = 0,
    string? Current = null,
    int Found = 0,
    int Xml = 0,
    int Failed = 0);

/// <summary>One invoice (or one list) that could not be fetched, with enough to try it again.</summary>
public sealed record PortalFetchFailure(
    string Invoice,
    string Step,
    string Message,
    PortalInvoiceDirection? Direction = null,
    PortalInvoiceHeader? Header = null)
{
    /// <summary>An invoice failure can be retried on its own; a list failure means the whole list is missing.</summary>
    public bool CanRetry => Header is not null;
}

public sealed record FetchPortalInvoicesResult(
    int Queried,
    int Added,
    int Updated,
    int Duplicates,
    int Rejected,
    int OriginalXml,
    int WithoutOriginalXml,
    IReadOnlyList<PortalFetchFailure> Failures)
{
    /// <summary>Failures the "try again" button can act on.</summary>
    public IReadOnlyList<PortalFetchFailure> Retryable => Failures.Where(f => f.CanRetry).ToList();
}

/// <summary>
/// The whole portal run, in two passes so the screen can show "downloaded of total": first every list is read and
/// its invoices collected, then each invoice's detail JSON and original XML are downloaded. The files go to the
/// ordinary import, so the inbox, the duplicate check and the voucher rules stay in one place (ADR-062).
/// </summary>
public sealed class FetchPortalInvoicesHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    IDatasetContext dataset,
    IClock clock,
    IPortalCredentialStore credentials,
    IPortalSessionFactory sessions,
    ICommandHandler<ImportEInvoicesCommand, Result<ImportEInvoicesResult>> import)
    : ICommandHandler<FetchPortalInvoicesCommand, Result<FetchPortalInvoicesResult>>
{
    private const int ImportBatchSize = 200;

    public async Task<Result<FetchPortalInvoicesResult>> HandleAsync(
        FetchPortalInvoicesCommand command,
        CancellationToken cancellationToken = default)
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

        if (command.To < command.From)
        {
            return new Error("portal.dates", PortalTexts.DatesReversed);
        }

        var retry = command.Retry?.Where(f => f.CanRetry).ToList() ?? [];
        var scopes = new List<(PortalInvoiceDirection Direction, PortalListScope Scope)>();
        if (retry.Count == 0)
        {
            if (command.IncludePurchase)
            {
                scopes.AddRange(PortalQueryScope.For(PortalInvoiceDirection.Purchase, command.Groups)
                    .Select(scope => (PortalInvoiceDirection.Purchase, scope)));
            }

            if (command.IncludeSold)
            {
                scopes.AddRange(PortalQueryScope.For(PortalInvoiceDirection.Sale, command.Groups)
                    .Select(scope => (PortalInvoiceDirection.Sale, scope)));
            }

            if (scopes.Count == 0)
            {
                return new Error("portal.directions", PortalTexts.NoListSelected);
            }
        }

        var credential = await credentials.FindAsync(dataset.Session!.CompanyId, cancellationToken);
        if (credential is null || string.IsNullOrEmpty(credential.Password))
        {
            return new Error("portal.credentials_missing", PortalTexts.CredentialsMissing);
        }

        await using var db = dbFactory.Create();
        var run = new PortalFetchRun(command.From, command.To, command.IncludePurchase, command.IncludeSold, clock.Now, isRetry: retry.Count > 0);
        db.PortalFetchRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);

        // The original XML is only requested for invoices that do not have one yet; the detail JSON is always taken
        // again because it says what the invoice is today (canceled, replaced).
        var existing = await db.EInvoices.ToListAsync(cancellationToken);
        var withXml = existing
            .Where(x => x.SourceKind == EInvoiceSourceKind.Xml)
            .Select(XmlKey)
            .ToHashSet();

        // Invoices the portal already said have no original XML; asking again only costs a request.
        var xmlMissing = existing
            .Where(x => x.SourceKind != EInvoiceSourceKind.Xml && x.OriginalXmlMissingAt is not null)
            .Select(XmlKey)
            .ToHashSet();

        // Failures are remembered per invoice so a later run can take just those, without listing the portal again.
        var pendingRows = (await db.PortalPendingInvoices.ToListAsync(cancellationToken))
            .ToDictionary(Key, row => row);
        var pending = new PendingBook(db, pendingRows, clock.Now);

        var totals = new Totals();
        var failures = new List<PortalFetchFailure>();
        var missingXmlNow = new List<(PortalInvoiceDirection Direction, PortalInvoiceHeader Header)>();

        try
        {
            using var session = sessions.Create(command.Prompter);
            command.Progress?.Report(new PortalFetchProgress(PortalFetchStage.SigningIn, taxCode));

            var signIn = await session.SignInAsync(credential.Username, credential.Password!, cancellationToken);
            if (!signIn.Success)
            {
                await FinishAsync(db, run, PortalFetchOutcome.Failed, totals, signIn.Message, CancellationToken.None);
                return new Error("portal.sign_in", signIn.Message ?? PortalTexts.LoginFailed);
            }

            var found = new List<(PortalInvoiceDirection Direction, PortalInvoiceHeader Header)>();
            if (retry.Count > 0)
            {
                found.AddRange(retry.Select(f => (f.Direction ?? PortalInvoiceDirection.Purchase, f.Header!)));
            }
            else
            {
                for (var index = 0; index < scopes.Count; index++)
                {
                    await ListScopeAsync(session, command, scopes[index], index + 1, scopes.Count, found, failures, cancellationToken);
                }
            }

            totals.Queried = found.Count;
            await DownloadAsync(
                session, command, found, withXml, xmlMissing, pending, totals, failures, missingXmlNow, cancellationToken);
            await MarkOriginalXmlMissingAsync(db, missingXmlNow, clock.Now, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            await FinishAsync(db, run, PortalFetchOutcome.Canceled, totals, PortalTexts.Cancelled, CancellationToken.None);
            throw;
        }

        var outcome = failures.Count == 0
            ? PortalFetchOutcome.Succeeded
            : totals.Queried == 0 ? PortalFetchOutcome.Failed : PortalFetchOutcome.Partial;
        await FinishAsync(db, run, outcome, totals, failures.FirstOrDefault()?.Message, cancellationToken);

        return Result.Success(new FetchPortalInvoicesResult(
            totals.Queried,
            totals.Added,
            totals.Updated,
            totals.Duplicates,
            totals.Rejected,
            totals.OriginalXml,
            totals.WithoutOriginalXml,
            failures));
    }

    /// <summary>
    /// Reads one list and every page of it. A failure is recorded and the rest still runs: the other date chunks of
    /// this list, then the other lists.
    /// </summary>
    private static async Task ListScopeAsync(
        IPortalSession session,
        FetchPortalInvoicesCommand command,
        (PortalInvoiceDirection Direction, PortalListScope Scope) scope,
        int index,
        int count,
        List<(PortalInvoiceDirection Direction, PortalInvoiceHeader Header)> found,
        List<PortalFetchFailure> failures,
        CancellationToken cancellationToken)
    {
        var label = Describe(scope.Direction, scope.Scope);

        // Different sellers often share a series and number, so the seller and the template are part of the key.
        var seen = new HashSet<(EInvoiceDirection, bool, string, string, string, string)>();
        var chunks = new Queue<(DateOnly From, DateOnly To)>();
        chunks.Enqueue((command.From, command.To));

        while (chunks.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (from, to) = chunks.Dequeue();
            string? state = null;

            while (true)
            {
                command.Progress?.Report(new PortalFetchProgress(
                    PortalFetchStage.Listing, label, index, count, Found: found.Count));

                var page = await session.QueryAsync(
                    new PortalInvoiceQuery(scope.Direction, scope.Scope.Subsystem, from, to, scope.Scope.ResultFilter, state),
                    cancellationToken);

                if (!page.Success)
                {
                    if (page.Failure == PortalQueryFailure.DayLimit && page.LimitDays is int limit)
                    {
                        // One part means the range already fits the stated limit; asking again would never end.
                        var parts = PortalDateChunks.Split(from, to, limit);
                        if (parts.Count > 1)
                        {
                            foreach (var part in parts)
                            {
                                chunks.Enqueue(part);
                            }

                            break;
                        }
                    }

                    // The other chunks would fail the same way without a session, and a user who closed the CAPTCHA
                    // dialog must not be asked again for each of them. Any other failure may pass, so go on.
                    var stop = page.Failure is PortalQueryFailure.Unauthorized or PortalQueryFailure.CaptchaCancelled;

                    // The dates are named only when the rest of the list is still read.
                    var failed = stop || (from, to) == (command.From, command.To)
                        ? label
                        : string.Create(CultureInfo.InvariantCulture, $"{label} · {from:dd/MM/yyyy} – {to:dd/MM/yyyy}");
                    failures.Add(new PortalFetchFailure(failed, "Danh sách", page.Message ?? PortalTexts.QueryFailed));
                    if (stop)
                    {
                        return;
                    }

                    break;
                }

                foreach (var invoice in page.Page!.Invoices)
                {
                    if (seen.Add(Key(scope.Direction, invoice)))
                    {
                        found.Add((scope.Direction, invoice));
                    }
                }

                state = page.Page.NextState;
                if (state is null)
                {
                    break;
                }
            }
        }
    }

    /// <summary>Downloads the detail and the original XML of every invoice, importing in batches as it goes.</summary>
    private async Task DownloadAsync(
        IPortalSession session,
        FetchPortalInvoicesCommand command,
        List<(PortalInvoiceDirection Direction, PortalInvoiceHeader Header)> found,
        HashSet<(EInvoiceDirection, string, string, string)> withXml,
        HashSet<(EInvoiceDirection, string, string, string)> xmlMissing,
        PendingBook pending,
        Totals totals,
        List<PortalFetchFailure> failures,
        List<(PortalInvoiceDirection Direction, PortalInvoiceHeader Header)> missingXmlNow,
        CancellationToken cancellationToken)
    {
        var files = new List<EInvoiceSourceFile>();
        var done = 0;

        foreach (var (direction, header) in found)
        {
            cancellationToken.ThrowIfCancellationRequested();
            done++;
            var label = $"{header.Series} / {header.InvoiceNo}";
            command.Progress?.Report(new PortalFetchProgress(
                PortalFetchStage.Downloading, "Đang tải chi tiết và XML gốc", done - 1, found.Count, label,
                Found: found.Count, Xml: totals.OriginalXml, Failed: failures.Count));

            var detail = await session.GetDetailAsync(header, cancellationToken);
            if (detail.Success)
            {
                files.Add(new EInvoiceSourceFile(JsonName(header), detail.Json!));
                pending.Taken(direction, header, detail: true, xml: false);
            }
            else
            {
                failures.Add(new PortalFetchFailure(label, "Chi tiết", WithStatus(detail.Message, detail.HttpStatus), direction, header));
                pending.Failed(direction, header, detail: true, xml: true, detail.Message, detail.HttpStatus);
            }

            var key = (
                direction == PortalInvoiceDirection.Purchase ? EInvoiceDirection.Purchase : EInvoiceDirection.Sale,
                EInvoice.NormalizeTaxCode(header.SellerTaxCode),
                header.Series.Trim().ToUpperInvariant(),
                EInvoice.NormalizeInvoiceNo(header.InvoiceNo));
            if (withXml.Contains(key))
            {
                pending.Taken(direction, header, detail: false, xml: true);
            }
            else if (xmlMissing.Contains(key))
            {
                totals.WithoutOriginalXml++;
            }
            else if (command.DownloadOriginalXml)
            {
                var xml = await session.GetOriginalXmlAsync(header, cancellationToken);
                if (xml.Success)
                {
                    files.Add(new EInvoiceSourceFile(XmlName(header, xml.IsZip), xml.Content!));
                    totals.OriginalXml++;
                    withXml.Add(key);
                    pending.Taken(direction, header, detail: false, xml: true);
                }
                else if (xml.Failure == PortalXmlFailure.NotAvailable)
                {
                    totals.WithoutOriginalXml++;
                    pending.Taken(direction, header, detail: false, xml: true);
                    missingXmlNow.Add((direction, header));
                }
                else
                {
                    failures.Add(new PortalFetchFailure(label, "XML gốc", WithStatus(xml.Message, xml.HttpStatus), direction, header));
                    pending.Failed(direction, header, detail: false, xml: true, xml.Message, xml.HttpStatus);
                }
            }

            if (files.Count >= ImportBatchSize)
            {
                command.Progress?.Report(new PortalFetchProgress(
                    PortalFetchStage.Importing, "Nhập vào hộp thư", done, found.Count,
                    Found: found.Count, Xml: totals.OriginalXml, Failed: failures.Count));
                await ImportAsync(files, totals, failures, cancellationToken);
            }
        }

        if (files.Count > 0)
        {
            command.Progress?.Report(new PortalFetchProgress(
                PortalFetchStage.Importing, "Nhập vào hộp thư", found.Count, found.Count,
                Found: found.Count, Xml: totals.OriginalXml, Failed: failures.Count));
            await ImportAsync(files, totals, failures, cancellationToken);
        }

        command.Progress?.Report(new PortalFetchProgress(
            PortalFetchStage.Downloading, "Đã tải xong", found.Count, found.Count, null,
            Found: found.Count, Xml: totals.OriginalXml, Failed: failures.Count));
    }

    private async Task ImportAsync(
        List<EInvoiceSourceFile> files,
        Totals totals,
        List<PortalFetchFailure> failures,
        CancellationToken cancellationToken)
    {
        var imported = await import.HandleAsync(new ImportEInvoicesCommand(files), cancellationToken);
        files.Clear();

        if (imported.IsFailure)
        {
            failures.Add(new PortalFetchFailure("Nhập hộp thư", "Nhập", imported.Error!.Message));
            return;
        }

        totals.Add(imported.Value);
    }

    private async Task FinishAsync(
        IDatasetDbContext db,
        PortalFetchRun run,
        PortalFetchOutcome outcome,
        Totals totals,
        string? error,
        CancellationToken cancellationToken)
    {
        run.Finish(outcome, totals.Queried, totals.Added, totals.Duplicates, totals.Rejected, error, clock.Now);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static (EInvoiceDirection Direction, bool IsCashRegister, string Seller, string Template, string Series, string No) Key(
        PortalInvoiceDirection direction, PortalInvoiceHeader header) =>
        (direction == PortalInvoiceDirection.Purchase ? EInvoiceDirection.Purchase : EInvoiceDirection.Sale,
            header.Subsystem == PortalInvoiceSubsystem.Pos,
            EInvoice.NormalizeTaxCode(header.SellerTaxCode),
            header.TemplateCode.Trim(),
            header.Series.Trim().ToUpperInvariant(),
            EInvoice.NormalizeInvoiceNo(header.InvoiceNo));

    private static (EInvoiceDirection, bool, string, string, string, string) Key(PortalPendingInvoice row) =>
        (row.Direction, row.IsCashRegister, row.SellerTaxCode, row.TemplateCode, row.Series, row.InvoiceNo);

    /// <summary>Keeps the queue of invoices still to download in step with what this run saw.</summary>
    private sealed class PendingBook(
        IDatasetDbContext db,
        Dictionary<(EInvoiceDirection, bool, string, string, string, string), PortalPendingInvoice> rows,
        DateTimeOffset now)
    {
        public void Failed(
            PortalInvoiceDirection direction,
            PortalInvoiceHeader header,
            bool detail,
            bool xml,
            string? message,
            int? status)
        {
            var key = Key(direction, header);
            if (rows.TryGetValue(key, out var row))
            {
                row.FailedAgain(detail, xml, message, status, now);
                return;
            }

            row = new PortalPendingInvoice(
                key.Direction, key.IsCashRegister, key.Seller, key.Template, key.Series, key.No,
                detail, xml, message, status, now);
            rows[key] = row;
            db.PortalPendingInvoices.Add(row);
        }

        public void Taken(PortalInvoiceDirection direction, PortalInvoiceHeader header, bool detail, bool xml)
        {
            var key = Key(direction, header);
            if (!rows.TryGetValue(key, out var row))
            {
                return;
            }

            if (detail)
            {
                row.DetailTaken();
            }

            if (xml)
            {
                row.XmlTaken();
            }

            if (row.IsResolved)
            {
                rows.Remove(key);
                db.PortalPendingInvoices.Remove(row);
            }
        }
    }

    private static (EInvoiceDirection, string, string, string) XmlKey(EInvoice invoice) =>
        (invoice.Direction, invoice.SellerTaxCode, invoice.Series, invoice.InvoiceNo);

    /// <summary>
    /// Remembers, after the import, which invoices the portal has no XML for. The row may have been created by this
    /// very run, which is why this is done once at the end instead of while downloading.
    /// </summary>
    private static async Task MarkOriginalXmlMissingAsync(
        IDatasetDbContext db,
        List<(PortalInvoiceDirection Direction, PortalInvoiceHeader Header)> missing,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (missing.Count == 0)
        {
            return;
        }

        var sellers = missing.Select(x => EInvoice.NormalizeTaxCode(x.Header.SellerTaxCode)).Distinct().ToList();
        var rows = await db.EInvoices.Where(x => sellers.Contains(x.SellerTaxCode)).ToListAsync(cancellationToken);
        var byKey = new Dictionary<(EInvoiceDirection, string, string, string), EInvoice>();
        foreach (var row in rows)
        {
            byKey.TryAdd(XmlKey(row), row);
        }

        foreach (var (direction, header) in missing)
        {
            var key = (
                direction == PortalInvoiceDirection.Purchase ? EInvoiceDirection.Purchase : EInvoiceDirection.Sale,
                EInvoice.NormalizeTaxCode(header.SellerTaxCode),
                header.Series.Trim().ToUpperInvariant(),
                EInvoice.NormalizeInvoiceNo(header.InvoiceNo));
            if (byKey.TryGetValue(key, out var row))
            {
                row.MarkOriginalXmlMissing(now);
            }
        }
    }

    private static string WithStatus(string? message, int? status) =>
        status is null ? message ?? string.Empty : $"{message} (HTTP {status})";

    private static string Describe(PortalInvoiceDirection direction, PortalListScope scope) =>
        (direction == PortalInvoiceDirection.Purchase ? "Mua vào" : "Bán ra")
        + (scope.Subsystem == PortalInvoiceSubsystem.Pos ? " · máy tính tiền" : " · hóa đơn thường")
        + (scope.ResultFilter is int filter ? $" · nhóm {filter}" : string.Empty);

    private static string JsonName(PortalInvoiceHeader invoice) => Name(invoice, ".json");

    private static string XmlName(PortalInvoiceHeader invoice, bool isZip) => Name(invoice, isZip ? ".zip" : ".xml");

    private static string Name(PortalInvoiceHeader invoice, string extension)
    {
        var series = string.Concat(invoice.Series.Where(c => !Path.GetInvalidFileNameChars().Contains(c)));
        var no = string.Concat(invoice.InvoiceNo.Where(c => !Path.GetInvalidFileNameChars().Contains(c)));
        return $"portal_{series}_{no}{extension}";
    }

    private sealed class Totals
    {
        public int Queried { get; set; }

        public int Added { get; private set; }

        public int Updated { get; private set; }

        public int Duplicates { get; private set; }

        public int Rejected { get; private set; }

        public int OriginalXml { get; set; }

        public int WithoutOriginalXml { get; set; }

        public void Add(ImportEInvoicesResult result)
        {
            Added += result.Added;
            Updated += result.Updated;
            Duplicates += result.Duplicates;
            Rejected += result.Rejected.Count;
        }
    }
}

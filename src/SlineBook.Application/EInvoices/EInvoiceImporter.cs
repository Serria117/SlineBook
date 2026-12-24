using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Persistence;
using SlineBook.Domain.Common;
using SlineBook.Domain.EInvoices;

namespace SlineBook.Application.EInvoices;

/// <param name="KeepExistingPortalJson">
/// Never replace a stored detail JSON: a source that rewrites the JSON (the SLINE store keeps it as JSONB) always has
/// another SHA, so it would look newer every time (ADR-076).
/// </param>
internal sealed record EInvoiceImportOptions(bool KeepExistingPortalJson = false);

/// <summary>What one batch did. <see cref="Rows"/> tells which row each accepted source ended up in.</summary>
internal sealed record EInvoiceImportOutcome(
    IReadOnlyList<EInvoice> Added,
    int Duplicates,
    int Updated,
    IReadOnlyList<RejectedEInvoice> Rejected,
    IReadOnlyDictionary<ReadEInvoice, EInvoice> Rows);

/// <summary>
/// The rules that take invoices into the inbox, shared by the file import and the store sync. Works on the caller's
/// context and does not save, so each caller owns its transaction.
/// </summary>
internal static class EInvoiceImporter
{
    public static async Task<EInvoiceImportOutcome> ImportAsync(
        IDatasetDbContext db,
        string companyTaxCode,
        IReadOnlyList<ReadEInvoice> sources,
        EInvoiceImportOptions options,
        CancellationToken cancellationToken)
    {
        var rejected = new List<RejectedEInvoice>();
        var candidates = new List<(ReadEInvoice Source, EInvoice Invoice)>();
        foreach (var source in sources)
        {
            if (source.Content is not { } content)
            {
                rejected.Add(new RejectedEInvoice(source.FileName, source.Error ?? EInvoiceTexts.Unreadable));
                continue;
            }

            EInvoiceDirection direction;
            if (EInvoice.NormalizeTaxCode(content.BuyerTaxCode) == companyTaxCode)
            {
                direction = EInvoiceDirection.Purchase;
            }
            else if (EInvoice.NormalizeTaxCode(content.SellerTaxCode) == companyTaxCode)
            {
                direction = EInvoiceDirection.Sale;
            }
            else
            {
                rejected.Add(new RejectedEInvoice(source.FileName, EInvoiceTexts.OtherCompany));
                continue;
            }

            try
            {
                candidates.Add((source, EInvoice.Create(direction, content, source.Kind)));
            }
            catch (DomainException ex)
            {
                rejected.Add(new RejectedEInvoice(source.FileName, ex.Message));
            }
        }

        var sellers = candidates.Select(c => c.Invoice.SellerTaxCode).Distinct().ToList();

        // Only what the incoming invoices can touch: their numbers, the numbers they refer to, and the stored
        // invoices that refer to them, so a replacement is marked whichever of the two arrives first. Sales of a whole
        // year would otherwise be loaded for every batch.
        var incoming = candidates.Select(c => c.Invoice.InvoiceNo).Distinct().ToList();
        var numbers = incoming
            .Concat(candidates.Select(c => c.Invoice.RelatedInvoiceNo).OfType<string>())
            .Distinct()
            .ToList();
        var existing = await db.EInvoices
            .Where(x => sellers.Contains(x.SellerTaxCode)
                && (numbers.Contains(x.InvoiceNo) || (x.RelatedInvoiceNo != null && incoming.Contains(x.RelatedInvoiceNo))))
            .ToListAsync(cancellationToken);
        var ids = existing.Select(x => x.Id).ToList();

        // The portal's detail JSON is a snapshot of what the invoice says today, so a newer one replaces the older
        // even when vouchers were made from it (ADR-062). The original XML is a legal file: only added, never replaced.
        var portalDetails = (await db.EInvoiceFiles
                .Where(f => ids.Contains(f.EInvoiceId) && f.Kind == EInvoiceSourceKind.PortalJson)
                .ToListAsync(cancellationToken))
            .ToDictionary(f => f.EInvoiceId);
        var originalXml = (await db.EInvoiceFiles
                .Where(f => ids.Contains(f.EInvoiceId) && f.Kind == EInvoiceSourceKind.Xml)
                .Select(f => new { f.EInvoiceId, f.Sha256 })
                .ToListAsync(cancellationToken))
            .Select(f => (f.EInvoiceId, f.Sha256))
            .ToHashSet();

        var linked = (await db.EInvoiceVouchers.Where(l => ids.Contains(l.EInvoiceId)).Select(l => l.EInvoiceId)
            .ToListAsync(cancellationToken)).ToHashSet();
        var known = existing.ToLookup(x => (x.SellerTaxCode, x.Series, x.InvoiceNo))
            .ToDictionary(g => g.Key, g => g.ToList());

        var added = new Dictionary<Guid, EInvoice>();
        var attached = new Dictionary<Guid, List<EInvoiceFile>>();
        var duplicates = 0;
        var updated = 0;

        // A better source wins; within the same source, one with lines wins over one without (ADR-056, ADR-062).
        int Rank(EInvoice x) =>
            ((int)x.SourceKind * 2) + (x.Issues.HasFlag(EInvoiceIssues.MissingDetail) ? 0 : 1);

        // Stores the file that came with the source; null when there is nothing to store or it is already there.
        EInvoiceFile? KeepFile(EInvoice invoice, ReadEInvoice source)
        {
            var bytes = source.Kind == EInvoiceSourceKind.Xml ? source.Xml : source.RawSource ?? [];
            if (bytes.Length == 0)
            {
                return null;
            }

            var sha = Convert.ToHexString(SHA256.HashData(bytes));
            if (source.Kind == EInvoiceSourceKind.PortalJson)
            {
                if (portalDetails.TryGetValue(invoice.Id, out var current)
                    && (options.KeepExistingPortalJson || current.Sha256 == sha))
                {
                    return null;
                }

                if (current is not null)
                {
                    db.EInvoiceFiles.Remove(current);
                }
            }
            else if (!originalXml.Add((invoice.Id, sha)))
            {
                return null;
            }

            var file = new EInvoiceFile(invoice.Id, source.FileName, sha, bytes, source.Kind);
            db.EInvoiceFiles.Add(file);
            if (!attached.TryGetValue(invoice.Id, out var files))
            {
                attached[invoice.Id] = files = [];
            }

            files.Add(file);
            if (source.Kind == EInvoiceSourceKind.PortalJson)
            {
                portalDetails[invoice.Id] = file;
            }

            return file;
        }

        void Add(EInvoice invoice, ReadEInvoice source)
        {
            db.EInvoices.Add(invoice);
            added[invoice.Id] = invoice;
            KeepFile(invoice, source);
        }

        foreach (var (source, invoice) in candidates)
        {
            var key = (invoice.SellerTaxCode, invoice.Series, invoice.InvoiceNo);
            if (!known.TryGetValue(key, out var same))
            {
                known[key] = same = [];
            }

            // A source without a template code stands for whichever template the series and number have.
            var match = same.FirstOrDefault(x => x.TemplateCode == invoice.TemplateCode
                || x.TemplateCode.Length == 0 || invoice.TemplateCode.Length == 0);
            if (match is null)
            {
                same.Add(invoice);
                Add(invoice, source);
                continue;
            }

            // The portal is the authority on status: canceled, replaced, adjusted, and what it replaces.
            var statusChanged = match.SyncPortalStatus(invoice);

            if (Rank(invoice) <= Rank(match))
            {
                // The row stays. A newer detail JSON still says what the invoice says today, so it is kept.
                var kept = source.Kind == EInvoiceSourceKind.PortalJson && KeepFile(match, source) is not null;
                if (kept || statusChanged)
                {
                    updated++;
                }
                else
                {
                    duplicates++;
                }

                continue;
            }

            if (linked.Contains(match.Id))
            {
                // Vouchers were made from it: keep what was reviewed, take in only the files and the status above.
                if (KeepFile(match, source) is not null)
                {
                    match.NoteSource(source.Kind);
                    updated++;
                }
                else
                {
                    duplicates++;
                }

                continue;
            }

            invoice.AddIssues(match.Issues & (EInvoiceIssues.Canceled | EInvoiceIssues.Replaced));
            if (match.Status == EInvoiceStatus.Ignored)
            {
                invoice.Ignore();
            }

            // The detail JSON stays with the invoice when a better source takes the row over; the next fetch would
            // otherwise have to download it again.
            if ((source.Kind != EInvoiceSourceKind.PortalJson || options.KeepExistingPortalJson)
                && portalDetails.Remove(match.Id, out var detail))
            {
                var carried = new EInvoiceFile(invoice.Id, detail.FileName, detail.Sha256, detail.Content, EInvoiceSourceKind.PortalJson);
                db.EInvoiceFiles.Add(carried);
                portalDetails[invoice.Id] = carried;
                if (!attached.TryGetValue(invoice.Id, out var carriedWith))
                {
                    attached[invoice.Id] = carriedWith = [];
                }

                carriedWith.Add(carried);
            }

            if (!added.Remove(match.Id))
            {
                updated++;
            }

            if (attached.Remove(match.Id, out var previous))
            {
                foreach (var file in previous.Where(f => db.Entry(f).State != EntityState.Deleted))
                {
                    db.EInvoiceFiles.Remove(file);
                }
            }

            if (match.StoreDeletedAt is { } deletedAt)
            {
                invoice.MarkStoreDeleted(deletedAt);
            }

            db.EInvoices.Remove(match);
            same.Remove(match);
            same.Add(invoice);
            Add(invoice, source);
            if (existing.Contains(match))
            {
                added.Remove(invoice.Id);
            }
        }

        // A replacement may arrive before or after the invoice it replaces.
        var all = known.Values.SelectMany(x => x).ToList();
        foreach (var replacement in all.Where(x => x.Relation == EInvoiceRelation.Replacement && x.RelatedInvoiceNo is not null))
        {
            var originalKey = (replacement.SellerTaxCode, replacement.RelatedSeries ?? replacement.Series, replacement.RelatedInvoiceNo!);
            var template = replacement.RelatedTemplateCode ?? replacement.TemplateCode;
            if (known.TryGetValue(originalKey, out var originals))
            {
                originals.FirstOrDefault(x => x.TemplateCode == template || x.TemplateCode.Length == 0 || template.Length == 0)?.MarkReplaced();
            }
        }

        // A source can have been overtaken by a better one later in the same batch, so its row is looked up last.
        var rows = new Dictionary<ReadEInvoice, EInvoice>(ReferenceEqualityComparer.Instance);
        foreach (var (source, invoice) in candidates)
        {
            var same = known[(invoice.SellerTaxCode, invoice.Series, invoice.InvoiceNo)];
            rows[source] = same.FirstOrDefault(x => x.TemplateCode == invoice.TemplateCode
                || x.TemplateCode.Length == 0 || invoice.TemplateCode.Length == 0) ?? same[^1];
        }

        return new EInvoiceImportOutcome(added.Values.ToList(), duplicates, updated, rejected, rows);
    }
}

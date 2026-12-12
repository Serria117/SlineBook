using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Common;
using SlineBook.Domain.EInvoices;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.EInvoices;

public sealed record ImportEInvoicesCommand(IReadOnlyList<EInvoiceSourceFile> Files);

public sealed record RejectedEInvoice(string FileName, string Reason);

public sealed record ImportEInvoicesResult(
    int Added, int Duplicates, IReadOnlyList<RejectedEInvoice> Rejected, int AddedSales = 0, int Updated = 0);

/// <summary>
/// Puts invoice files into the inbox: purchases and sales of this company, told apart by tax code, each invoice once.
/// Nothing is posted and no catalog is touched.
/// </summary>
public sealed class ImportEInvoicesHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    IDatasetContext dataset,
    IEInvoiceReader reader) : ICommandHandler<ImportEInvoicesCommand, Result<ImportEInvoicesResult>>
{
    public async Task<Result<ImportEInvoicesResult>> HandleAsync(ImportEInvoicesCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherCreate) is { } forbidden)
        {
            return forbidden;
        }

        var companyTaxCode = EInvoice.NormalizeTaxCode(dataset.Session?.TaxCode);
        if (companyTaxCode.Length == 0)
        {
            return new Error("einvoice.company_tax_code", EInvoiceTexts.CompanyTaxCodeMissing);
        }

        var rejected = new List<RejectedEInvoice>();
        var candidates = new List<(ReadEInvoice Source, EInvoice Invoice)>();
        foreach (var source in command.Files.SelectMany(reader.Read))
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

        await using var db = dbFactory.Create();
        var sellers = candidates.Select(c => c.Invoice.SellerTaxCode).Distinct().ToList();
        var existing = await db.EInvoices
            .Where(x => sellers.Contains(x.SellerTaxCode))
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
                if (portalDetails.TryGetValue(invoice.Id, out var current) && current.Sha256 == sha)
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
            if (source.Kind != EInvoiceSourceKind.PortalJson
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

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            return new Error("einvoice.concurrent_import", EInvoiceTexts.ImportedElsewhere);
        }

        return Result.Success(new ImportEInvoicesResult(
            added.Count, duplicates, rejected, added.Values.Count(x => x.Direction == EInvoiceDirection.Sale), updated));
    }

}

public sealed record ListEInvoicesQuery(
    string? Search = null, DateOnly? From = null, DateOnly? To = null, bool IncludeIgnored = false,
    EInvoiceDirection Direction = EInvoiceDirection.Purchase);

public sealed record EInvoiceListItem(
    Guid Id,
    DateOnly InvoiceDate,
    string TemplateCode,
    string Series,
    string InvoiceNo,
    string PartyTaxCode,
    string PartyName,
    decimal TotalBeforeTax,
    decimal TotalTax,
    decimal TotalAmount,
    string Currency,
    EInvoiceIssues Issues,
    EInvoiceRelation Relation,
    EInvoiceStatus Status,
    EInvoiceSourceKind SourceKind,
    string? EnteredOnVouchers,
    string? LinkedVouchers,
    IReadOnlyList<EInvoiceLinkedVoucher>? Vouchers = null);

/// <summary>A voucher made from or attached to an e-invoice.</summary>
public sealed record EInvoiceLinkedVoucher(Guid Id, string Number, VoucherType Type);

public sealed class ListEInvoicesHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<ListEInvoicesQuery, Result<IReadOnlyList<EInvoiceListItem>>>
{
    public async Task<Result<IReadOnlyList<EInvoiceListItem>>> HandleAsync(ListEInvoicesQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var invoices = db.EInvoices.AsNoTracking().Where(x => x.Direction == query.Direction);
        if (!query.IncludeIgnored)
        {
            invoices = invoices.Where(x => x.Status != EInvoiceStatus.Ignored);
        }

        if (query.From is { } from)
        {
            invoices = invoices.Where(x => x.InvoiceDate >= from);
        }

        if (query.To is { } to)
        {
            invoices = invoices.Where(x => x.InvoiceDate <= to);
        }

        foreach (var term in SearchText.Terms(query.Search))
        {
            invoices = invoices.Where(x => x.SearchText.Contains(term));
        }

        var rows = await invoices
            .OrderByDescending(x => x.InvoiceDate).ThenBy(x => x.Series).ThenByDescending(x => x.InvoiceNo)
            .ToListAsync(cancellationToken);
        var entered = await EnteredByHandAsync(db, rows, cancellationToken);
        var ids = rows.Select(x => x.Id).ToList();
        var linked = (await db.EInvoiceVouchers.AsNoTracking()
                .Where(l => ids.Contains(l.EInvoiceId))
                .Join(db.Vouchers, l => l.VoucherId, v => v.Id, (l, v) => new { l.EInvoiceId, v.Id, v.Number, v.Type })
                .ToListAsync(cancellationToken))
            .GroupBy(x => x.EInvoiceId)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => x.Number, StringComparer.Ordinal).Select(x => new EInvoiceLinkedVoucher(x.Id, x.Number, x.Type)).ToList());

        return Result.Success<IReadOnlyList<EInvoiceListItem>>(rows
            .Select(x => new EInvoiceListItem(
                x.Id, x.InvoiceDate, x.TemplateCode, x.Series, x.InvoiceNo, x.PartyTaxCode, x.PartyName,
                x.TotalBeforeTax, x.TotalTax, x.TotalAmount, x.Currency, x.Issues, x.Relation, x.Status, x.SourceKind,
                entered.GetValueOrDefault(x.Id),
                linked.TryGetValue(x.Id, out var vouchers) ? string.Join(", ", vouchers.Select(v => v.Number)) : null,
                linked.GetValueOrDefault(x.Id)))
            .ToList());
    }

    /// <summary>Vouchers that already carry the invoice, so it is not entered a second time. All of one direction.</summary>
    internal static async Task<Dictionary<Guid, string>> EnteredByHandAsync(
        IDatasetDbContext db, List<EInvoice> invoices, CancellationToken cancellationToken)
    {
        if (invoices.Count == 0)
        {
            return [];
        }

        var dates = invoices.Select(x => (DateOnly?)x.InvoiceDate).Distinct().ToList();
        // A purchase is recognised by the seller's tax code; a sale carries the company's own numbering.
        var isSale = invoices[0].Direction == EInvoiceDirection.Sale;
        var type = isSale ? VoucherType.SalesInvoice : VoucherType.PurchaseInvoice;
        var lines = await db.Vouchers.AsNoTracking()
            .Where(v => v.Type == type)
            .SelectMany(v => v.VatLines
                .Where(l => l.InvoiceNo != null && dates.Contains(l.InvoiceDate))
                .Select(l => new { v.Number, l.InvoiceSeries, l.InvoiceNo, l.InvoiceDate, l.PartnerTaxCode }))
            .ToListAsync(cancellationToken);
        var byKey = lines.ToLookup(l => (isSale ? string.Empty : EInvoice.NormalizeTaxCode(l.PartnerTaxCode), EInvoice.NormalizeInvoiceNo(l.InvoiceNo), l.InvoiceDate));

        var result = new Dictionary<Guid, string>();
        foreach (var invoice in invoices)
        {
            // People type the series with or without the template digit in front.
            var numbers = byKey[(isSale ? string.Empty : invoice.SellerTaxCode, invoice.InvoiceNo, invoice.InvoiceDate)]
                .Where(l => string.IsNullOrWhiteSpace(l.InvoiceSeries)
                    || l.InvoiceSeries.Trim().Equals(invoice.Series, StringComparison.OrdinalIgnoreCase)
                    || l.InvoiceSeries.Trim().Equals(invoice.TemplateCode + invoice.Series, StringComparison.OrdinalIgnoreCase)
                    || (invoice.TemplateCode.Length == 0 && l.InvoiceSeries.Trim().Length == invoice.Series.Length + 1
                        && char.IsDigit(l.InvoiceSeries.Trim()[0])
                        && l.InvoiceSeries.Trim().EndsWith(invoice.Series, StringComparison.OrdinalIgnoreCase)))
                .Select(l => l.Number)
                .Distinct()
                .ToList();
            if (numbers.Count > 0)
            {
                result[invoice.Id] = string.Join(", ", numbers);
            }
        }

        return result;
    }
}

public sealed record GetEInvoiceQuery(Guid Id);

public sealed record EInvoiceLineDto(
    int LineNo, int? Nature, string? SellerItemCode, string ItemName, string? UnitName, decimal? Quantity, decimal? UnitPrice,
    decimal DiscountAmount, decimal Amount, string? VatRateText);

public sealed record EInvoiceTaxDto(string VatRateText, decimal Amount, decimal TaxAmount);

public sealed record EInvoiceDto(
    Guid Id,
    DateOnly InvoiceDate,
    string TemplateCode,
    string Series,
    string InvoiceNo,
    string SellerTaxCode,
    string SellerName,
    string? SellerAddress,
    string? PaymentMethodText,
    string Currency,
    decimal ExchangeRate,
    decimal TotalBeforeTax,
    decimal TotalTax,
    decimal TotalFee,
    decimal TotalAmount,
    EInvoiceIssues Issues,
    EInvoiceRelation Relation,
    string? RelatedSeries,
    string? RelatedInvoiceNo,
    EInvoiceStatus Status,
    IReadOnlyList<EInvoiceLineDto> Lines,
    IReadOnlyList<EInvoiceTaxDto> Taxes,
    EInvoiceDirection Direction,
    string PartyTaxCode,
    string PartyName,
    string? PartyAddress,
    string? BuyerTaxCode = null,
    string? BuyerName = null,
    string? BuyerAddress = null);

public sealed class GetEInvoiceHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<GetEInvoiceQuery, Result<EInvoiceDto>>
{
    public async Task<Result<EInvoiceDto>> HandleAsync(GetEInvoiceQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var x = await db.EInvoices.AsNoTracking().Include(i => i.Lines).Include(i => i.Taxes)
            .SingleOrDefaultAsync(i => i.Id == query.Id, cancellationToken);
        if (x is null)
        {
            return new Error("einvoice.not_found", EInvoiceTexts.NotFound);
        }

        return Result.Success(ToDto(x));
    }

    internal static EInvoiceDto ToDto(EInvoice x) =>
        new(
            x.Id, x.InvoiceDate, x.TemplateCode, x.Series, x.InvoiceNo, x.SellerTaxCode, x.SellerName, x.SellerAddress,
            x.PaymentMethodText, x.Currency, x.ExchangeRate, x.TotalBeforeTax, x.TotalTax, x.TotalFee, x.TotalAmount,
            x.Issues, x.Relation, x.RelatedSeries, x.RelatedInvoiceNo, x.Status,
            x.Lines.OrderBy(l => l.LineNo)
                .Select(l => new EInvoiceLineDto(l.LineNo, l.Nature, l.SellerItemCode, l.ItemName, l.UnitName, l.Quantity, l.UnitPrice, l.DiscountAmount, l.Amount, l.VatRateText))
                .ToList(),
            x.Taxes.OrderBy(t => t.LineNo).Select(t => new EInvoiceTaxDto(t.VatRateText, t.Amount, t.TaxAmount)).ToList(),
            x.Direction, x.PartyTaxCode, x.PartyName, x.PartyAddress, x.BuyerTaxCode, x.BuyerName, x.BuyerAddress);
}

public sealed record SetEInvoiceIgnoredCommand(Guid Id, bool Ignored);

public sealed class SetEInvoiceIgnoredHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<SetEInvoiceIgnoredCommand, Result>
{
    public async Task<Result> HandleAsync(SetEInvoiceIgnoredCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherUpdate) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        var invoice = await db.EInvoices.SingleOrDefaultAsync(i => i.Id == command.Id, cancellationToken);
        if (invoice is null)
        {
            return Result.Failure(new Error("einvoice.not_found", EInvoiceTexts.NotFound));
        }

        if (command.Ignored)
        {
            invoice.Ignore();
        }
        else
        {
            invoice.Restore();
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record DeleteEInvoiceCommand(Guid Id);

/// <summary>Removes an invoice from the inbox with its file; it can be imported again.</summary>
public sealed class DeleteEInvoiceHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<DeleteEInvoiceCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteEInvoiceCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherDelete) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        var invoice = await db.EInvoices.SingleOrDefaultAsync(i => i.Id == command.Id, cancellationToken);
        if (invoice is null)
        {
            return Result.Failure(new Error("einvoice.not_found", EInvoiceTexts.NotFound));
        }

        if (await db.EInvoiceVouchers.AnyAsync(l => l.EInvoiceId == invoice.Id, cancellationToken))
        {
            return Result.Failure(new Error("einvoice.already_linked", EInvoiceTexts.AlreadyLinked));
        }

        // The invoice was deleted on purpose, so its place in the retry queue goes with it (otherwise a later
        // retry would quietly bring it back).
        var pending = await db.PortalPendingInvoices
            .Where(p => p.Direction == invoice.Direction
                && p.SellerTaxCode == invoice.SellerTaxCode
                && p.TemplateCode == invoice.TemplateCode
                && p.Series == invoice.Series
                && p.InvoiceNo == invoice.InvoiceNo)
            .ToListAsync(cancellationToken);
        db.PortalPendingInvoices.RemoveRange(pending);

        db.EInvoices.Remove(invoice);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

internal static class EInvoiceTexts
{
    public const string CompanyTaxCodeMissing = "Đơn vị chưa có mã số thuế nên không đối chiếu được hóa đơn. Hãy khai báo mã số thuế của đơn vị trước.";
    public const string Unreadable = "Không đọc được tệp.";
    public const string OtherCompany = "Cả người mua và người bán đều không phải đơn vị này.";
    public const string ImportedElsewhere = "Có hóa đơn vừa được nhập ở nơi khác. Hãy nạp lại.";
    public const string NotFound = "Hóa đơn không còn trong danh sách.";
    public const string OriginalRequired = "Hãy chọn chứng từ của hóa đơn gốc.";
    public const string DifferenceLine = "Chênh lệch theo hóa đơn thay thế số {0}, thuế suất {1}";
    public const string ReplacementDescription = "Hóa đơn {0} thay thế hóa đơn {1}";
    public const string AdjustmentDescription = "Hóa đơn {0} điều chỉnh hóa đơn {1}";
    public const string OldLeftUnposted = "Chứng từ cũ đã bỏ ghi sổ và vẫn còn ở trạng thái nháp.";
    public const string OldNotDeleted = "Đã lập chứng từ mới {0} nhưng chưa xóa được chứng từ cũ: {1}";
    public const string ManualOnly = "Không lập được theo cách này: hóa đơn điều chỉnh, thay thế dùng nút Xử lý; hóa đơn ngoại tệ, có phí, lệch tổng hoặc thuế suất lạ phải nhập tay.";
    public const string AlreadyLinked = "Hóa đơn đã gắn với chứng từ. Hãy xóa chứng từ nháp trước.";
    public const string NothingToLink = "Không tìm thấy chứng từ nhập tay nào của hóa đơn này.";
    public const string PartnerExists = "Đã có đối tượng mang mã số thuế này. Hãy chọn đối tượng đó.";
    public const string AccountRequired = "Mỗi dòng phải có tài khoản ghi Nợ.";
    public const string FactorInvalid = "Hệ số quy đổi phải lớn hơn 0.";
    public const string ItemNotFound = "Mặt hàng đã chọn không còn trong danh mục.";
    public const string ItemCodeTaken = "Mã hàng \"{0}\" đã có trong danh mục.";
    public const string ItemKindMismatch = "\"{0}\" không phải dịch vụ nên không ghi vào TK {1}. Chọn tài khoản kho, hoặc ghi thẳng tài khoản (không gắn mặt hàng).";
    public const string CodeTaken = "Có mã vừa được dùng ở nơi khác. Hãy thử lại.";
    public const string VoucherDescription = "Mua theo hóa đơn {0} số {1}";
    public const string RetailPartnerName = "Khách lẻ";
    public const string AlreadyEntered = "Đã có trên chứng từ {0}; bấm Liên kết.";
    public const string BatchLockedPeriod = "Kỳ của hóa đơn đã khóa sổ.";
    public const string BatchZeroLines = "Có dòng 0 đồng bị bỏ qua, cần xem.";
    public const string BatchPartner = "Chưa xác định chắc đối tượng.";
    public const string BatchLines = "Có dòng chưa khớp chắc.";
    public const string BatchWarehouse = "Chưa chọn kho cho hàng hóa của đối tượng này.";
    public const string MemoryNotFound = "Dòng ghi nhớ không còn.";
    public const string SaleDescription = "Bán theo hóa đơn {0} số {1}";
    public const string AndInvoice = ", {0} số {1}";
    public const string FillOnePartner = "Chỉ lấy chung được các hóa đơn của cùng một đối tượng.";
    public const string FillPickPartner = "Hãy chọn đối tượng trên chứng từ trước, rồi chọn lại hóa đơn.";
    public const string FillMixedKinds = "Hóa đơn gồm cả hàng hóa, dịch vụ hoặc tài sản cố định. Hãy dùng nút Lập chứng từ ở danh sách hóa đơn để tách tự động.";
    public const string FillRateUnknown = "Không xác định được thuế suất của hóa đơn, hãy nhập tay.";
}

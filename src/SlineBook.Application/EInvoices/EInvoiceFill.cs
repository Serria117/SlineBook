using SlineBook.Application.Accounts;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Catalogs;
using SlineBook.Domain.EInvoices;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.EInvoices;

/// <summary>
/// What a voucher being typed by hand takes from e-invoices of one partner. Nothing is saved; the invoices are tied to
/// the voucher when it is (<see cref="Invoices.SaveInvoiceCommand.EInvoiceIds"/>).
/// </summary>
public sealed record FillFromEInvoicesQuery(IReadOnlyList<Guid> Ids, VoucherType Type, Guid? PartnerId = null);

public sealed record EInvoiceFillLine(
    Guid? ItemId, string ItemName, string? UnitName, decimal? Quantity, decimal? UnitPrice,
    decimal Amount, decimal DiscountAmount, Guid? AccountId, string? VatKey);

public sealed record EInvoiceFillSource(Guid Id, string Series, string InvoiceNo, bool HasVat);

/// <summary>
/// When <see cref="NewPartner"/> is set the partner is not in the catalog yet and nothing else is filled: create it and
/// ask again. A null <see cref="Kind"/> means the lines do not say whether they are goods or services.
/// </summary>
public sealed record EInvoiceFill(
    Guid? PartnerId,
    NewEInvoicePartner? NewPartner,
    TradeKind? Kind,
    bool IsFixedAsset,
    DateOnly InvoiceDate,
    DateOnly PostingDate,
    string Description,
    IReadOnlyList<EInvoiceFillLine> Lines,
    IReadOnlyList<VatLineInput> VatLines,
    IReadOnlyList<EInvoiceFillSource> Sources,
    int SkippedLines);

public sealed class FillFromEInvoicesHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    IQueryHandler<GetEInvoiceDraftQuery, Result<EInvoiceDraft>> drafts,
    AccountRuleStore accountRules)
    : IQueryHandler<FillFromEInvoicesQuery, Result<EInvoiceFill>>
{
    public async Task<Result<EInvoiceFill>> HandleAsync(FillFromEInvoicesQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherCreate) is { } forbidden)
        {
            return forbidden;
        }

        var isSale = query.Type == VoucherType.SalesInvoice;
        var found = new List<EInvoiceDraft>();
        var partnerId = query.PartnerId;
        foreach (var id in query.Ids.Distinct())
        {
            var draft = await drafts.HandleAsync(new GetEInvoiceDraftQuery(id, partnerId), cancellationToken);
            if (draft.IsFailure)
            {
                return draft.Error!;
            }

            partnerId ??= draft.Value.PartnerId;
            found.Add(draft.Value);
        }

        if (found.Count == 0)
        {
            return new Error("einvoice.not_found", EInvoiceTexts.NotFound);
        }

        var first = found[0].Invoice;
        if (found.Any(d => d.Invoice.PartyTaxCode != first.PartyTaxCode
            || (first.PartyTaxCode.Length == 0 && d.Invoice.PartyName != first.PartyName)
            || (d.Invoice.Direction == EInvoiceDirection.Sale) != isSale))
        {
            return new Error("einvoice.fill_partners", EInvoiceTexts.FillOnePartner);
        }

        var date = found.Max(d => d.Invoice.InvoiceDate);
        var postingDate = found.Max(d => d.PostingDate);
        if (partnerId is null)
        {
            // Without a tax code, or with several partners carrying it, only the user knows which partner it is.
            return first.PartyTaxCode.Length == 0 || found[0].PartnerCandidates.Count > 0
                ? new Error("einvoice.fill_pick_partner", EInvoiceTexts.FillPickPartner)
                : Result.Success(new EInvoiceFill(
                    null, new NewEInvoicePartner(first.PartyName, first.PartyTaxCode, first.PartyAddress), null, false,
                    date, postingDate, string.Empty, [], [], [], 0));
        }

        var rules = await accountRules.LoadAsync(cancellationToken);
        await using var db = dbFactory.Create();
        var accounts = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Number, cancellationToken);
        var items = await db.Items.AsNoTracking().ToDictionaryAsync(i => i.Id, cancellationToken);
        var units = await db.CatalogItems.AsNoTracking().Where(u => u.CatalogType == "units")
            .ToDictionaryAsync(u => u.Id, u => u.Name, cancellationToken);
        var lines = new List<EInvoiceFillLine>();
        var vatLines = new List<VatLineInput>();
        var groups = new HashSet<int>();
        foreach (var draft in found)
        {
            var invoice = draft.Invoice;
            var vat = draft.Vat ?? [];
            if (vat.Count == 0 && invoice.TotalTax != 0m)
            {
                return new Error("einvoice.line_without_rate", EInvoiceTexts.FillRateUnknown);
            }

            if (draft.Collapse && draft.DefaultAccountId is { } oneAccount)
            {
                var keys = draft.Lines.Select(l => CreateEInvoiceVouchersHandler.KeyOf(l.VatRateText)).Distinct().ToList();
                lines.Add(new EInvoiceFillLine(
                    null, Cut(draft.CollapseDescription, VoucherLine.ItemNameMaxLength), null, null, null,
                    draft.Lines.Sum(l => l.Amount), 0m, oneAccount, keys.Count == 1 ? keys[0] : null));
                AddGroup(oneAccount, null);
            }
            else
            {
                var source = invoice.Lines.ToDictionary(l => l.LineNo);
                foreach (var line in draft.Lines)
                {
                    var item = line.ItemId is { } itemId ? items.GetValueOrDefault(itemId) : null;
                    var factor = line.UnitFactor > 0m ? line.UnitFactor : 1m;
                    var unitName = factor != 1m && item?.UnitId is { } unitId ? units.GetValueOrDefault(unitId) : line.UnitName;
                    var price = source.GetValueOrDefault(line.LineNo)?.UnitPrice;
                    lines.Add(new EInvoiceFillLine(
                        item?.Id,
                        Cut(item?.Name ?? line.ItemName.ReplaceLineEndings(" "), VoucherLine.ItemNameMaxLength),
                        unitName is null ? null : Cut(unitName, VoucherLine.UnitNameMaxLength),
                        line.Quantity is >= 0m ? line.Quantity * factor : null,
                        price is >= 0m ? Math.Round(price.Value / factor, 6, MidpointRounding.AwayFromZero) : null,
                        line.Amount, line.DiscountAmount, line.AccountId, CreateEInvoiceVouchersHandler.KeyOf(line.VatRateText)));
                    AddGroup(line.AccountId, item);
                }
            }

            vatLines.AddRange(vat.Select(s => new VatLineInput(
                isSale ? VatDirection.Output : VatDirection.Input, s.GoodsAmount, s.Percent, s.VatAmount, s.IsManual, true,
                Cut(invoice.Series, VatLine.SeriesMaxLength), invoice.InvoiceNo, invoice.InvoiceDate,
                invoice.PartyTaxCode.Length > 0 ? invoice.PartyTaxCode : null, Category: s.Category)));
        }

        if (groups.Count > 1)
        {
            return new Error("einvoice.fill_mixed", EInvoiceTexts.FillMixedKinds);
        }

        TradeKind? kind = groups.Count == 0 ? null : groups.Single() == 1 ? TradeKind.Services : TradeKind.Goods;
        var description = string.Format(
            CultureInfo.InvariantCulture, isSale ? EInvoiceTexts.SaleDescription : EInvoiceTexts.VoucherDescription,
            first.TemplateCode + first.Series, first.InvoiceNo);
        foreach (var other in found.Skip(1).Select(d => d.Invoice))
        {
            description += string.Format(CultureInfo.InvariantCulture, EInvoiceTexts.AndInvoice, other.TemplateCode + other.Series, other.InvoiceNo);
        }

        return Result.Success(new EInvoiceFill(
            partnerId, null, kind, groups.Contains(2), date, postingDate, Cut(description, Voucher.DescriptionMaxLength),
            lines, vatLines,
            found.Select(d => new EInvoiceFillSource(
                d.Invoice.Id, Cut(d.Invoice.Series, VatLine.SeriesMaxLength), d.Invoice.InvoiceNo, d.Vat is { Count: > 0 })).ToList(),
            found.Sum(d => d.SkippedLines)));

        // Which voucher the line belongs on: 0 goods, 1 services, 2 fixed assets; unknown accounts say nothing.
        void AddGroup(Guid? accountId, Item? item)
        {
            if (item?.Kind == ItemKind.Service)
            {
                groups.Add(1);
            }
            else if (accountId is { } id && accounts.TryGetValue(id, out var number))
            {
                if (isSale)
                {
                    var goods = rules.AllowsSale(number, TradeKind.Goods);
                    var services = rules.AllowsSale(number, TradeKind.Services);
                    if (item is not null || goods != services)
                    {
                        groups.Add(item is not null || goods ? 0 : 1);
                    }
                }
                else
                {
                    groups.Add(rules.AllowsPurchase(number, TradeKind.Goods, true) ? 2
                        : rules.AllowsPurchase(number, TradeKind.Goods, false) ? 0 : 1);
                }
            }
        }

        static string Cut(string text, int maxLength) => text.Length <= maxLength ? text : text[..maxLength];
    }
}

/// <summary>Ties the invoices a hand-typed voucher was filled from, in the voucher's own transaction.</summary>
internal static class EInvoiceFillLinks
{
    public static async Task<Error?> AddAsync(IDatasetDbContext db, IReadOnlyList<Guid> ids, Voucher voucher, CancellationToken cancellationToken)
    {
        var direction = voucher.Type == VoucherType.SalesInvoice ? EInvoiceDirection.Sale : EInvoiceDirection.Purchase;
        foreach (var id in ids.Distinct())
        {
            var invoice = await db.EInvoices.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (invoice is null || invoice.Direction != direction)
            {
                return new Error("einvoice.not_found", EInvoiceTexts.NotFound);
            }

            var links = await db.EInvoiceVouchers.Where(l => l.EInvoiceId == id).Select(l => l.VoucherId).ToListAsync(cancellationToken);
            if (links.Contains(voucher.Id))
            {
                continue;
            }

            if (links.Count > 0)
            {
                return new Error("einvoice.already_linked", EInvoiceTexts.AlreadyLinked);
            }

            if (!EInvoicePosting.CanGenerate(invoice.Issues))
            {
                return new Error("einvoice.manual_only", EInvoiceTexts.ManualOnly);
            }

            db.EInvoiceVouchers.Add(new EInvoiceVoucher(id, voucher.Id, EInvoiceLinkKind.Generated));
        }

        await db.SaveChangesAsync(cancellationToken);
        return null;
    }
}

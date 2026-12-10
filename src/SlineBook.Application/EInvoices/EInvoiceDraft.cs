using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Catalogs;
using SlineBook.Domain.Common;
using SlineBook.Domain.EInvoices;
using SlineBook.Domain.Partners;
using SlineBook.Domain.TaxCodes;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.EInvoices;

/// <summary>How a partner or a line was recognised.</summary>
public enum EInvoiceMatch
{
    None = 0,
    Remembered = 1,
    TaxCode = 2,
    SeveralTaxCode = 3,
    Branch = 4,
    SameName = 5,
}

public sealed record EInvoiceDraftLine(
    int LineNo,
    string ItemName,
    string? SellerItemCode,
    string? UnitName,
    decimal? Quantity,
    decimal Amount,
    decimal DiscountAmount,
    string? VatRateText,
    EInvoiceMatch Match,
    Guid? ItemId,
    Guid? AccountId,
    decimal UnitFactor,
    bool NameChanged,
    IReadOnlyList<Guid> SuggestedItemIds,
    string SuggestedCode);

/// <summary>Proposal for turning an inbox invoice into vouchers; nothing is saved by asking for it.</summary>
public sealed record EInvoiceDraft(
    EInvoiceDto Invoice,
    Guid? PartnerId,
    EInvoiceMatch PartnerMatch,
    IReadOnlyList<Guid> PartnerCandidates,
    DateOnly PostingDate,
    bool PeriodMoved,
    Guid? WarehouseId,
    bool RememberedDefault,
    bool Collapse,
    Guid? DefaultAccountId,
    string CollapseDescription,
    IReadOnlyList<EInvoiceDraftLine> Lines,
    int SkippedLines);

/// <summary><see cref="PartnerId"/> is set when the user picks another partner than the one proposed.</summary>
public sealed record GetEInvoiceDraftQuery(Guid Id, Guid? PartnerId = null);

public sealed class GetEInvoiceDraftHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<GetEInvoiceDraftQuery, Result<EInvoiceDraft>>
{
    private const double SuggestionThreshold = 0.5d;

    public async Task<Result<EInvoiceDraft>> HandleAsync(GetEInvoiceDraftQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherCreate) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var invoice = await db.EInvoices.AsNoTracking().Include(x => x.Lines).Include(x => x.Taxes)
            .SingleOrDefaultAsync(x => x.Id == query.Id, cancellationToken);
        if (invoice is null)
        {
            return new Error("einvoice.not_found", EInvoiceTexts.NotFound);
        }

        if (!EInvoicePosting.CanGenerate(invoice.Issues))
        {
            return new Error("einvoice.manual_only", EInvoiceTexts.ManualOnly);
        }

        if (await db.EInvoiceVouchers.AnyAsync(l => l.EInvoiceId == invoice.Id, cancellationToken))
        {
            return new Error("einvoice.already_linked", EInvoiceTexts.AlreadyLinked);
        }

        IReadOnlyList<EInvoicePostingLine> posting;
        try
        {
            posting = EInvoicePosting.Lines(invoice.Lines, invoice.Taxes, invoice.TotalBeforeTax);
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }

        var (partnerId, partnerMatch, candidates) = await MatchPartnerAsync(db, invoice, query.PartnerId, cancellationToken);
        var defaults = partnerId is { } pid
            ? await db.PartnerImportDefaults.AsNoTracking()
                .SingleOrDefaultAsync(d => d.PartnerId == pid && d.Direction == invoice.Direction, cancellationToken)
            : null;
        var mappings = partnerId is { } mappedPartner
            ? await db.ItemMappings.AsNoTracking()
                .Where(m => m.PartnerId == mappedPartner && m.Direction == invoice.Direction)
                .ToListAsync(cancellationToken)
            : [];
        var items = await db.Items.AsNoTracking().Where(i => i.IsActive).ToListAsync(cancellationToken);
        var itemsById = items.ToDictionary(i => i.Id);
        var units = await db.CatalogItems.AsNoTracking().Where(u => u.CatalogType == "units")
            .ToDictionaryAsync(u => u.Id, u => u.Name, cancellationToken);
        var byName = items.ToLookup(i => ItemMapping.KeyOf(i.Name));
        var takenCodes = items.Select(i => i.CodeNormalized)
            .Concat(await db.Items.AsNoTracking().Where(i => !i.IsActive).Select(i => i.CodeNormalized).ToListAsync(cancellationToken))
            .ToHashSet();

        var source = invoice.Lines.ToDictionary(l => l.LineNo);
        var lines = new List<EInvoiceDraftLine>();
        var nextCode = 1;
        foreach (var line in posting)
        {
            var original = source[line.LineNo];
            var unitKey = ItemMapping.UnitKeyOf(original.UnitName);
            var codeKey = ItemMapping.KeyOf(original.SellerItemCode);
            var nameKey = ItemMapping.KeyOf(original.ItemName);
            var mapping = (codeKey.Length == 0 ? null : mappings.FirstOrDefault(m => m.KeyKind == ItemMatchKey.Code && m.Key == codeKey && m.UnitKey == unitKey))
                ?? mappings.FirstOrDefault(m => m.KeyKind == ItemMatchKey.Name && m.Key == nameKey && m.UnitKey == unitKey);

            var match = EInvoiceMatch.None;
            Guid? itemId = null;
            Guid? accountId = defaults?.AccountId;
            var factor = 1m;
            var nameChanged = false;
            if (mapping is not null && (mapping.ItemId is null || itemsById.ContainsKey(mapping.ItemId.Value)))
            {
                match = EInvoiceMatch.Remembered;
                itemId = mapping.ItemId;
                accountId = mapping.AccountId;
                factor = mapping.UnitFactor;
                nameChanged = ItemNameSimilarity.LooksDifferent(mapping.LastItemName, original.ItemName);
            }
            else
            {
                var same = byName[nameKey]
                    .Where(i => unitKey.Length == 0 || i.UnitId is null || ItemMapping.UnitKeyOf(units.GetValueOrDefault(i.UnitId.Value)) == unitKey)
                    .ToList();
                if (same.Count == 1)
                {
                    match = EInvoiceMatch.SameName;
                    itemId = same[0].Id;
                    accountId = same[0].PurchaseAccountId ?? accountId;
                }
            }

            var suggestions = itemId is not null
                ? []
                : items.Select(i => (i.Id, Score: ItemNameSimilarity.Score(i.Name, original.ItemName)))
                    .Where(x => x.Score >= SuggestionThreshold)
                    .OrderByDescending(x => x.Score)
                    .Take(3)
                    .Select(x => x.Id)
                    .ToList();

            // The seller's code is offered for a new item when it is free; otherwise a running code.
            var code = original.SellerItemCode?.Trim() ?? string.Empty;
            if (code.Length is 0 or > Item.CodeMaxLength || !takenCodes.Add(Item.NormalizeCode(code)))
            {
                do
                {
                    code = $"SP{nextCode++:0000}";
                }
                while (!takenCodes.Add(Item.NormalizeCode(code)));
            }

            lines.Add(new EInvoiceDraftLine(
                line.LineNo, original.ItemName, original.SellerItemCode, original.UnitName, original.Quantity,
                line.Amount, line.DiscountAmount, line.VatRateText, match, itemId, accountId, factor, nameChanged, suggestions, code));
        }

        var lockDate = (await db.PeriodLock.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.LockDate;
        var moved = lockDate is { } locked && invoice.InvoiceDate <= locked;
        var skipped = invoice.Lines.Count(l => l.Nature is not (EInvoiceLineNature.Note or EInvoiceLineNature.CommercialDiscount) && l.Amount <= 0m);
        var description = invoice.Lines.OrderBy(l => l.LineNo).Select(l => l.ItemName).FirstOrDefault(n => n.Length > 0) ?? invoice.SellerName;

        return Result.Success(new EInvoiceDraft(
            GetEInvoiceHandler.ToDto(invoice),
            partnerId,
            partnerMatch,
            candidates,
            moved ? lockDate!.Value.AddDays(1) : invoice.InvoiceDate,
            moved,
            defaults?.WarehouseId,
            defaults is not null,
            defaults?.Collapse ?? false,
            defaults?.AccountId,
            description.Length <= 255 ? description : description[..255],
            lines,
            skipped));
    }

    private static async Task<(Guid? PartnerId, EInvoiceMatch Match, IReadOnlyList<Guid> Candidates)> MatchPartnerAsync(
        IDatasetDbContext db, EInvoice invoice, Guid? chosen, CancellationToken cancellationToken)
    {
        if (chosen is not null)
        {
            return (chosen, EInvoiceMatch.None, []);
        }

        var remembered = await db.PartnerImportDefaults.AsNoTracking()
            .Where(d => d.Direction == invoice.Direction && d.SellerTaxCode == invoice.SellerTaxCode)
            .Select(d => (Guid?)d.PartnerId)
            .FirstOrDefaultAsync(cancellationToken);
        if (remembered is not null)
        {
            return (remembered, EInvoiceMatch.Remembered, []);
        }

        var same = await db.Partners.AsNoTracking()
            .Where(p => p.IsActive && p.TaxCode == invoice.SellerTaxCode)
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);
        if (same.Count == 1)
        {
            return (same[0], EInvoiceMatch.TaxCode, []);
        }

        if (same.Count > 1)
        {
            return (null, EInvoiceMatch.SeveralTaxCode, same);
        }

        // A branch and its parent share the first ten digits; they are never merged by themselves.
        if (invoice.SellerTaxCode.Length >= 10 && TaxCode.TryParse(invoice.SellerTaxCode, out _))
        {
            var root = invoice.SellerTaxCode[..10];
            var related = await db.Partners.AsNoTracking()
                .Where(p => p.IsActive && p.TaxCode != null && p.TaxCode.StartsWith(root))
                .Select(p => p.Id)
                .ToListAsync(cancellationToken);
            if (related.Count > 0)
            {
                return (null, EInvoiceMatch.Branch, related);
            }
        }

        return (null, EInvoiceMatch.None, []);
    }
}

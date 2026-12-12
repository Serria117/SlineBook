using SlineBook.Application.Accounts;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Invoices;
using SlineBook.Application.Partners;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Catalogs;
using SlineBook.Domain.Common;
using SlineBook.Domain.EInvoices;
using SlineBook.Domain.Partners;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.EInvoices;

public sealed record NewEInvoicePartner(string Name, string? TaxCode, string? Address);

public sealed record NewEInvoiceItem(string Code, string Name, ItemKind Kind);

/// <summary>The user's choice for one line: an item (existing or new) or only an account.</summary>
public sealed record EInvoiceLineChoice(int LineNo, Guid? ItemId, NewEInvoiceItem? NewItem, Guid AccountId, decimal UnitFactor = 1m);

/// <summary>The whole invoice as one line on one account (D13).</summary>
public sealed record EInvoiceCollapseChoice(Guid AccountId, string Description);

public sealed record CreateEInvoiceVouchersCommand(
    Guid InvoiceId,
    Guid? PartnerId,
    NewEInvoicePartner? NewPartner,
    DateOnly PostingDate,
    bool IsDeductible,
    Guid? WarehouseId,
    EInvoiceCollapseChoice? Collapse,
    IReadOnlyList<EInvoiceLineChoice> Lines,
    bool RememberAsRetail = false,
    bool UnassignedIsService = false,
    bool AsReplacement = false);

public sealed record CreatedEInvoiceVouchers(IReadOnlyList<string> Numbers);

/// <summary>
/// Makes draft purchase or sales vouchers from an inbox invoice (D9: never posted), one per kind (goods, services,
/// fixed assets). New partner, items, vouchers, links and the remembered choices are saved together or not at all.
/// </summary>
public sealed class CreateEInvoiceVouchersHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    ICurrentSession session,
    IClock clock,
    PostingAccountResolver resolver,
    AccountRuleStore accountRules) : ICommandHandler<CreateEInvoiceVouchersCommand, Result<CreatedEInvoiceVouchers>>
{
    private sealed record Row(int Group, Guid AccountId, decimal Amount, decimal DiscountAmount, string? VatRateText, string Description, Item? Item, string? UnitName, decimal? Quantity, decimal? UnitPrice);

    public async Task<Result<CreatedEInvoiceVouchers>> HandleAsync(CreateEInvoiceVouchersCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherCreate) is { } forbidden)
        {
            return forbidden;
        }

        if (command.NewPartner is not null && authorizer.Require(PermissionCodes.PartnerCreate) is { } noPartner)
        {
            return noPartner;
        }

        if (command.Collapse is null && command.Lines.Any(l => l.NewItem is not null) && authorizer.Require(PermissionCodes.CatalogManage) is { } noCatalog)
        {
            return noCatalog;
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var invoice = await db.EInvoices.Include(x => x.Lines).Include(x => x.Taxes)
                .SingleOrDefaultAsync(x => x.Id == command.InvoiceId, cancellationToken);
            if (invoice is null)
            {
                return new Error("einvoice.not_found", EInvoiceTexts.NotFound);
            }

            if (!EInvoicePosting.CanGenerate(invoice, command.AsReplacement))
            {
                return new Error("einvoice.manual_only", EInvoiceTexts.ManualOnly);
            }

            if (await db.EInvoiceVouchers.AnyAsync(l => l.EInvoiceId == invoice.Id, cancellationToken))
            {
                return new Error("einvoice.already_linked", EInvoiceTexts.AlreadyLinked);
            }

            var isSale = invoice.Direction == EInvoiceDirection.Sale;
            var partner = await PartnerAsync(db, command, isSale ? PartnerRoleType.Customer : PartnerRoleType.Supplier, cancellationToken);
            if (partner.IsFailure)
            {
                return partner.Error!;
            }

            var posting = EInvoicePosting.Lines(invoice.Lines, invoice.Taxes, invoice.TotalBeforeTax);
            var rows = await RowsAsync(db, command, invoice, posting, await accountRules.LoadAsync(cancellationToken), cancellationToken);
            if (rows.IsFailure)
            {
                return rows.Error!;
            }

            var groups = rows.Value.Select(r => r.Group).Distinct().Order().ToList();
            var shares = EInvoicePosting.Vat(
                command.Collapse is null
                    ? rows.Value.Select(r => (r.Group, r.Amount, r.VatRateText)).ToList()
                    : posting.Select(l => (groups[0], l.Amount, l.VatRateText)).ToList(),
                invoice.Taxes,
                invoice.TotalTax);

            var save = new SaveInvoiceHandler(dbFactory, authorizer, session, clock, resolver, accountRules);
            var numbers = new List<string>();
            foreach (var group in groups)
            {
                var kind = group == 1 ? TradeKind.Services : TradeKind.Goods;
                var saved = await save.SaveInTransactionAsync(
                    db,
                    new SaveInvoiceCommand(
                        null,
                        isSale ? VoucherType.SalesInvoice : VoucherType.PurchaseInvoice,
                        null,
                        command.PostingDate,
                        command.PostingDate,
                        invoice.InvoiceDate,
                        partner.Value.Id,
                        Describe(invoice),
                        rows.Value.Where(r => r.Group == group)
                            .Select(r => new InvoiceLineInput(
                                r.AccountId, r.Amount, r.Description, ItemId: r.Item?.Id, ItemName: Cut(r.Item?.Name ?? r.Description, VoucherLine.ItemNameMaxLength),
                                Quantity: r.Quantity, UnitPrice: r.UnitPrice, UnitName: Cut(r.UnitName, VoucherLine.UnitNameMaxLength),
                                WarehouseId: r.Item is { Kind: not ItemKind.Service } && group == 0 ? command.WarehouseId : null,
                                DiscountAmount: r.DiscountAmount,
                                VatKey: KeyOf(r.VatRateText)))
                            .ToList(),
                        shares.Where(s => s.Group == group)
                            .Select(s => new VatLineInput(
                                isSale ? VatDirection.Output : VatDirection.Input, s.GoodsAmount, s.Percent, s.VatAmount, s.IsManual, isSale || command.IsDeductible,
                                Cut(invoice.Series, VatLine.SeriesMaxLength), invoice.InvoiceNo, invoice.InvoiceDate,
                                invoice.PartyTaxCode.Length > 0 ? invoice.PartyTaxCode : null,
                                Category: s.Category))
                            .ToList(),
                        IsFixedAsset: group == 2,
                        TradeKind: kind),
                    cancellationToken);
                if (saved.IsFailure)
                {
                    return saved.Error!;
                }

                db.EInvoiceVouchers.Add(new EInvoiceVoucher(invoice.Id, saved.Value.Invoice.Id, EInvoiceLinkKind.Generated));
                numbers.Add(saved.Value.Invoice.Number);
            }

            await RememberAsync(db, command, invoice, partner.Value.Id, rows.Value, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success(new CreatedEInvoiceVouchers(numbers));
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            return new Error("einvoice.duplicate_key", EInvoiceTexts.CodeTaken);
        }
    }

    private async Task<Result<Partner>> PartnerAsync(
        IDatasetDbContext db, CreateEInvoiceVouchersCommand command, PartnerRoleType role, CancellationToken cancellationToken)
    {
        var wanted = new PartnerRoleSettings(role);
        if (command.NewPartner is { } info)
        {
            if (TaxCodeCheck.Validate(info.TaxCode) is { } taxError)
            {
                return new Error("partner.tax_code_format", taxError);
            }

            if (!string.IsNullOrWhiteSpace(info.TaxCode)
                && (await PartnerDuplicates.FindAsync(db, info.TaxCode, null, cancellationToken)).Count > 0)
            {
                return new Error("einvoice.partner_exists", EInvoiceTexts.PartnerExists);
            }

            var create = new SavePartnerCommand(
                null, null, true, PartnerKind.Organization,
                new PartnerInfo(info.Name, TaxCode: info.TaxCode, Address: Cut(info.Address, 500)), [wanted]);
            var created = await SavePartnerHandler.CreateAsync(db, create, cancellationToken);
            if (created.IsFailure)
            {
                return created.Error!;
            }

            created.Value.SetRoles([wanted], new Dictionary<Guid, PartnerGroup>());
            await db.SaveChangesAsync(cancellationToken);
            return created;
        }

        var partner = await db.Partners.Include(p => p.Roles).SingleOrDefaultAsync(p => p.Id == command.PartnerId, cancellationToken);
        if (partner is null)
        {
            return new Error("invoice.partner_required", VoucherTexts.InvoicePartnerRequired);
        }

        if (!partner.HasRole(role))
        {
            if (authorizer.Require(PermissionCodes.PartnerUpdate) is { } noUpdate)
            {
                return noUpdate;
            }

            var settings = partner.Roles
                .Select(r => new PartnerRoleSettings(r.Role, r.GroupId, r.AccountCode, r.PaymentTermDays, r.CreditLimit, r.EmployeeInChargeId))
                .Append(wanted)
                .ToList();
            partner.SetRoles(settings, await PartnerValidation.GroupsAsync(db, settings, cancellationToken));
            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Success(partner);
    }

    /// <summary>
    /// The voucher rows, creating the new items. The group is the voucher they go to: 0 goods, 1 services,
    /// 2 fixed assets, decided by the item's kind and the account.
    /// </summary>
    private static async Task<Result<List<Row>>> RowsAsync(
        IDatasetDbContext db, CreateEInvoiceVouchersCommand command, EInvoice invoice,
        IReadOnlyList<EInvoicePostingLine> posting, AccountRules rules, CancellationToken cancellationToken)
    {
        var accounts = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Number, cancellationToken);
        var isSale = invoice.Direction == EInvoiceDirection.Sale;
        int? GroupOf(Guid accountId, Item? item)
        {
            if (!accounts.TryGetValue(accountId, out var number))
            {
                return null;
            }

            if (item?.Kind == ItemKind.Service)
            {
                return 1;
            }

            if (isSale)
            {
                if (item is not null)
                {
                    return 0;
                }

                // 5111/5112 are goods, 5113 services; 511 and 5118 serve both, so the user says which.
                var goods = rules.AllowsSale(number, TradeKind.Goods);
                var services = rules.AllowsSale(number, TradeKind.Services);
                return goods && !services ? 0 : services && !goods ? 1 : command.UnassignedIsService ? 1 : 0;
            }

            if (rules.AllowsPurchase(number, TradeKind.Goods, true))
            {
                return 2;
            }

            return rules.AllowsPurchase(number, TradeKind.Goods, false) ? 0 : 1;
        }

        if (command.Collapse is { } collapse)
        {
            var group = GroupOf(collapse.AccountId, null);
            return group is null
                ? new Error("einvoice.account_required", EInvoiceTexts.AccountRequired)
                : Result.Success(new List<Row>
                {
                    new(group.Value, collapse.AccountId, posting.Sum(l => l.Amount), 0m, null,
                        Cut(collapse.Description, VoucherLine.DescriptionMaxLength) ?? invoice.PartyName, null, null, null, null),
                });
        }

        var source = invoice.Lines.ToDictionary(l => l.LineNo);
        var choices = command.Lines.ToDictionary(l => l.LineNo);
        var unitIds = await db.CatalogItems.Where(u => u.CatalogType == "units").ToListAsync(cancellationToken);
        var newItems = new Dictionary<string, Item>();
        var rows = new List<Row>();
        foreach (var line in posting)
        {
            var original = source[line.LineNo];
            if (!choices.TryGetValue(line.LineNo, out var choice) || !accounts.TryGetValue(choice.AccountId, out var accountNumber))
            {
                return new Error("einvoice.account_required", EInvoiceTexts.AccountRequired);
            }

            if (choice.UnitFactor <= 0m)
            {
                return new Error("einvoice.factor_invalid", EInvoiceTexts.FactorInvalid);
            }

            Item? item = null;
            if (choice.NewItem is { } newItem)
            {
                // Two lines given the same new code are one item.
                var code = Item.NormalizeCode(newItem.Code);
                if (!newItems.TryGetValue(code, out item))
                {
                    if (await db.Items.AnyAsync(x => x.CodeNormalized == code, cancellationToken))
                    {
                        return new Error("item.code_taken", string.Format(CultureInfo.InvariantCulture, EInvoiceTexts.ItemCodeTaken, newItem.Code));
                    }

                    var unit = UnitFor(db, unitIds, original.UnitName);
                    item = Item.Create(newItem.Code, Cut(newItem.Name, Item.NameMaxLength) ?? string.Empty, newItem.Kind, unit?.Id,
                        isSale ? null : choice.AccountId, isSale ? choice.AccountId : null, DefaultRate(line.VatRateText), null);
                    db.Items.Add(item);
                    newItems[code] = item;
                }
            }
            else if (choice.ItemId is { } itemId)
            {
                item = await db.Items.SingleOrDefaultAsync(x => x.Id == itemId, cancellationToken);
                if (item is null)
                {
                    return new Error("item.not_found", EInvoiceTexts.ItemNotFound);
                }
            }

            // With a factor the voucher counts in the item's unit; the money does not change.
            var factor = choice.UnitFactor;
            var unitName = factor != 1m && item?.UnitId is { } unitId ? unitIds.FirstOrDefault(u => u.Id == unitId)?.Name : original.UnitName;
            var group = GroupOf(choice.AccountId, item)!.Value;

            // A voucher only takes the item kinds its entry form offers.
            if (item is not null && !Item.KindsFor(!isSale, group == 1 ? TradeKind.Services : TradeKind.Goods).Contains(item.Kind))
            {
                return new Error("einvoice.item_kind", string.Format(CultureInfo.InvariantCulture, EInvoiceTexts.ItemKindMismatch, item.Name, accountNumber));
            }

            rows.Add(new Row(
                group, choice.AccountId, line.Amount, line.DiscountAmount, line.VatRateText,
                Cut(original.ItemName.ReplaceLineEndings(" "), VoucherLine.ItemNameMaxLength) ?? invoice.PartyName,
                item, unitName,
                original.Quantity is >= 0m ? original.Quantity * factor : null,
                original.UnitPrice is >= 0m ? Math.Round(original.UnitPrice.Value / factor, 6, MidpointRounding.AwayFromZero) : null));
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success(rows);
    }

    /// <summary>The rate of an invoice line as voucher lines record it; a collapsed line has none.</summary>
    internal static string? KeyOf(string? vatRateText) =>
        VatRateText.TryParse(vatRateText, out var category, out var percent) ? VatCost.KeyOf(category, percent) : null;

    private static CatalogItem? UnitFor(IDatasetDbContext db, List<CatalogItem> units, string? name)
    {
        var key = ItemMapping.UnitKeyOf(name);
        if (key.Length == 0)
        {
            return null;
        }

        var unit = units.FirstOrDefault(u => ItemMapping.UnitKeyOf(u.Name) == key);
        if (unit is null)
        {
            var text = Cut(name, CatalogItem.CodeMaxLength)!;
            if (units.Any(u => u.CodeNormalized == CatalogItem.NormalizeCode(text)))
            {
                return null;
            }

            unit = CatalogItem.Create("units", text, text);
            db.CatalogItems.Add(unit);
            units.Add(unit);
        }

        return unit;
    }

    private async Task RememberAsync(
        IDatasetDbContext db, CreateEInvoiceVouchersCommand command, EInvoice invoice, Guid partnerId,
        List<Row> rows, CancellationToken cancellationToken)
    {
        var defaults = await db.PartnerImportDefaults
            .SingleOrDefaultAsync(d => d.PartnerId == partnerId && d.Direction == invoice.Direction, cancellationToken);
        if (defaults is null)
        {
            defaults = new PartnerImportDefault(partnerId, invoice.Direction);
            db.PartnerImportDefaults.Add(defaults);
        }

        // The default account is the one that took the most money and had no item (items carry their own).
        var account = command.Collapse?.AccountId
            ?? rows.Where(r => r.Item is null).GroupBy(r => r.AccountId).OrderByDescending(g => g.Sum(r => r.Amount)).Select(g => (Guid?)g.Key).FirstOrDefault()
            ?? defaults.AccountId;
        var taxCode = invoice.PartyTaxCode;
        if (taxCode.Length == 0)
        {
            var retail = defaults.SellerTaxCode == PartnerImportDefault.RetailTaxCode || command.RememberAsRetail;
            taxCode = retail ? PartnerImportDefault.RetailTaxCode : string.Empty;
            if (command.RememberAsRetail)
            {
                var others = await db.PartnerImportDefaults
                    .Where(d => d.Direction == invoice.Direction && d.SellerTaxCode == PartnerImportDefault.RetailTaxCode && d.PartnerId != partnerId)
                    .ToListAsync(cancellationToken);
                others.ForEach(d => d.StopBeingRetail());
            }
        }

        defaults.Remember(taxCode, account, command.WarehouseId, command.Collapse is not null, command.UnassignedIsService);

        if (command.Collapse is not null)
        {
            return;
        }

        var mappings = await db.ItemMappings
            .Where(m => m.PartnerId == partnerId && m.Direction == invoice.Direction)
            .ToListAsync(cancellationToken);
        var source = invoice.Lines.ToDictionary(l => l.LineNo);
        var choices = command.Lines.ToDictionary(l => l.LineNo);
        var posting = EInvoicePosting.Lines(invoice.Lines, invoice.Taxes, invoice.TotalBeforeTax);
        for (var i = 0; i < posting.Count; i++)
        {
            var original = source[posting[i].LineNo];
            var unitKey = ItemMapping.UnitKeyOf(original.UnitName);
            foreach (var (kind, key) in new[]
            {
                (ItemMatchKey.Code, ItemMapping.KeyOf(original.SellerItemCode)),
                (ItemMatchKey.Name, ItemMapping.KeyOf(original.ItemName)),
            })
            {
                if (key.Length == 0)
                {
                    continue;
                }

                var mapping = mappings.FirstOrDefault(m => m.KeyKind == kind && m.Key == key && m.UnitKey == unitKey);
                if (mapping is null)
                {
                    mapping = new ItemMapping(partnerId, invoice.Direction, kind, key, unitKey);
                    db.ItemMappings.Add(mapping);
                    mappings.Add(mapping);
                }

                mapping.Remember(rows[i].Item?.Id, rows[i].AccountId, choices[posting[i].LineNo].UnitFactor, original.ItemName, clock.Now);
            }
        }
    }

    /// <summary>Retail sales share one partner, so the buyer's name goes into the description (D6).</summary>
    private static string Describe(EInvoice invoice)
    {
        var isSale = invoice.Direction == EInvoiceDirection.Sale;
        var text = string.Format(
            CultureInfo.InvariantCulture, isSale ? EInvoiceTexts.SaleDescription : EInvoiceTexts.VoucherDescription,
            invoice.TemplateCode + invoice.Series, invoice.InvoiceNo);
        if (isSale && invoice.PartyTaxCode.Length == 0 && invoice.PartyName.Length > 0)
        {
            text += " - " + invoice.PartyName;
        }

        return Cut(text, Voucher.DescriptionMaxLength)!;
    }

    private static decimal? DefaultRate(string? text) =>
        VatRateText.TryParse(text, out var category, out var percent) && category == VatCategory.Rate ? percent : null;

    private static string? Cut(string? value, int maxLength)
    {
        var text = value?.Trim();
        return string.IsNullOrEmpty(text) ? null : text.Length <= maxLength ? text : text[..maxLength];
    }
}

/// <summary>Ties an invoice to the vouchers that were already entered by hand for it.</summary>
public sealed record LinkEInvoiceCommand(Guid Id);

public sealed class LinkEInvoiceHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<LinkEInvoiceCommand, Result>
{
    public async Task<Result> HandleAsync(LinkEInvoiceCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherUpdate) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        var invoice = await db.EInvoices.SingleOrDefaultAsync(x => x.Id == command.Id, cancellationToken);
        if (invoice is null)
        {
            return Result.Failure(new Error("einvoice.not_found", EInvoiceTexts.NotFound));
        }

        var found = await ListEInvoicesHandler.EnteredByHandAsync(db, [invoice], cancellationToken);
        if (!found.TryGetValue(invoice.Id, out var numbers) || await db.EInvoiceVouchers.AnyAsync(l => l.EInvoiceId == invoice.Id, cancellationToken))
        {
            return Result.Failure(new Error("einvoice.nothing_to_link", EInvoiceTexts.NothingToLink));
        }

        var names = numbers.Split(", ");
        var type = invoice.Direction == EInvoiceDirection.Sale ? VoucherType.SalesInvoice : VoucherType.PurchaseInvoice;
        var vouchers = await db.Vouchers.AsNoTracking()
            .Where(v => v.Type == type && names.Contains(v.Number))
            .Select(v => v.Id)
            .ToListAsync(cancellationToken);
        foreach (var voucherId in vouchers)
        {
            db.EInvoiceVouchers.Add(new EInvoiceVoucher(invoice.Id, voucherId, EInvoiceLinkKind.Linked));
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

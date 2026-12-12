using SlineBook.Application.Accounts;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Catalogs;
using SlineBook.Domain.EInvoices;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.EInvoices;

public sealed record BatchCreateEInvoiceVouchersCommand(IReadOnlyList<Guid> InvoiceIds, bool CreateMissingPartners);

public sealed record SkippedEInvoice(string Invoice, string Reason);

public sealed record BatchEInvoiceResult(int Invoices, int Vouchers, IReadOnlyList<SkippedEInvoice> Skipped);

/// <summary>
/// Makes draft vouchers for the invoices that need no decision: partner and every line are known for certain from
/// what the user chose before (or the company's own item codes). Anything doubtful is left for the review dialog.
/// Each invoice is saved on its own, so one failure does not undo the others.
/// </summary>
public sealed class BatchCreateEInvoiceVouchersHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    ICurrentSession session,
    IClock clock,
    PostingAccountResolver resolver,
    AccountRuleStore accountRules) : ICommandHandler<BatchCreateEInvoiceVouchersCommand, Result<BatchEInvoiceResult>>
{
    public async Task<Result<BatchEInvoiceResult>> HandleAsync(BatchCreateEInvoiceVouchersCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherCreate) is { } forbidden)
        {
            return forbidden;
        }

        var drafts = new GetEInvoiceDraftHandler(dbFactory, authorizer, resolver, clock, accountRules);
        var create = new CreateEInvoiceVouchersHandler(dbFactory, authorizer, session, clock, resolver, accountRules);
        var skipped = new List<SkippedEInvoice>();
        var invoices = 0;
        var vouchers = 0;

        List<EInvoice> queue;
        await using (var db = dbFactory.Create())
        {
            queue = await db.EInvoices.AsNoTracking()
                .Where(x => command.InvoiceIds.Contains(x.Id) && x.Status == EInvoiceStatus.New
                    && !db.EInvoiceVouchers.Any(l => l.EInvoiceId == x.Id))
                .OrderBy(x => x.InvoiceDate).ThenBy(x => x.Series).ThenBy(x => x.InvoiceNo)
                .ToListAsync(cancellationToken);
        }

        foreach (var invoice in queue)
        {
            var label = $"{invoice.TemplateCode}{invoice.Series} {invoice.InvoiceNo}";
            await using (var db = dbFactory.Create())
            {
                if ((await ListEInvoicesHandler.EnteredByHandAsync(db, [invoice], cancellationToken)).TryGetValue(invoice.Id, out var entered))
                {
                    skipped.Add(new SkippedEInvoice(label, string.Format(System.Globalization.CultureInfo.InvariantCulture, EInvoiceTexts.AlreadyEntered, entered)));
                    continue;
                }
            }

            var draft = await drafts.HandleAsync(new GetEInvoiceDraftQuery(invoice.Id), cancellationToken);
            if (draft.IsFailure)
            {
                skipped.Add(new SkippedEInvoice(label, draft.Error!.Message));
                continue;
            }

            var (built, reason) = await BuildAsync(draft.Value, command.CreateMissingPartners, cancellationToken);
            if (built is null)
            {
                skipped.Add(new SkippedEInvoice(label, reason!));
                continue;
            }

            var result = await create.HandleAsync(built, cancellationToken);
            if (result.IsFailure)
            {
                skipped.Add(new SkippedEInvoice(label, result.Error!.Message));
                continue;
            }

            invoices++;
            vouchers += result.Value.Numbers.Count;
        }

        return Result.Success(new BatchEInvoiceResult(invoices, vouchers, skipped));
    }

    private async Task<(CreateEInvoiceVouchersCommand? Command, string? Reason)> BuildAsync(
        EInvoiceDraft draft, bool createMissingPartners, CancellationToken cancellationToken)
    {
        if (draft.PeriodMoved)
        {
            return (null, EInvoiceTexts.BatchLockedPeriod);
        }

        if (draft.SkippedLines > 0)
        {
            return (null, EInvoiceTexts.BatchZeroLines);
        }

        NewEInvoicePartner? newPartner = null;
        var sure = draft.PartnerMatch is EInvoiceMatch.Remembered or EInvoiceMatch.TaxCode or EInvoiceMatch.Retail;
        if (draft.PartnerId is null || !sure)
        {
            if (!createMissingPartners || draft.PartnerMatch != EInvoiceMatch.None || draft.Invoice.PartyTaxCode.Length == 0)
            {
                return (null, EInvoiceTexts.BatchPartner);
            }

            newPartner = new NewEInvoicePartner(draft.Invoice.PartyName, draft.Invoice.PartyTaxCode, draft.Invoice.PartyAddress);
        }

        var collapse = draft.Collapse && draft.DefaultAccountId is { } account
            ? new EInvoiceCollapseChoice(account, draft.CollapseDescription)
            : null;
        var choices = new List<EInvoiceLineChoice>();
        if (collapse is null)
        {
            if (draft.Lines.Any(l => l.AccountId is null || l.NameChanged || l.Match is not (EInvoiceMatch.Remembered or EInvoiceMatch.SameCode)))
            {
                return (null, EInvoiceTexts.BatchLines);
            }

            choices.AddRange(draft.Lines.Select(l => new EInvoiceLineChoice(l.LineNo, l.ItemId, null, l.AccountId!.Value, l.UnitFactor)));
        }

        // Without an earlier choice, stock must not be left out silently.
        if (!draft.RememberedDefault && collapse is null)
        {
            await using var db = dbFactory.Create();
            var itemIds = choices.Where(c => c.ItemId != null).Select(c => c.ItemId!.Value).ToList();
            if (await db.Items.AnyAsync(i => itemIds.Contains(i.Id) && i.Kind != ItemKind.Service, cancellationToken)
                && await db.CatalogItems.AnyAsync(w => w.CatalogType == "warehouses" && w.IsActive, cancellationToken))
            {
                return (null, EInvoiceTexts.BatchWarehouse);
            }
        }

        return (new CreateEInvoiceVouchersCommand(
            draft.Invoice.Id,
            newPartner is null ? draft.PartnerId : null,
            newPartner,
            draft.PostingDate,
            true,
            draft.WarehouseId,
            collapse,
            choices,
            UnassignedIsService: draft.UnassignedIsService), null);
    }
}

public sealed record ListEInvoiceMemoryQuery;

public sealed record ItemMappingRow(
    Guid Id,
    EInvoiceDirection Direction,
    string PartnerName,
    ItemMatchKey KeyKind,
    string Key,
    string LastItemName,
    string UnitKey,
    Guid? ItemId,
    string? ItemName,
    Guid AccountId,
    string AccountNumber,
    decimal UnitFactor,
    DateTimeOffset LastUsedAt);

public sealed record PartnerDefaultRow(
    Guid Id, EInvoiceDirection Direction, string PartnerName, bool IsRetail, string? AccountNumber, bool Collapse);

public sealed record EInvoiceMemory(IReadOnlyList<ItemMappingRow> Lines, IReadOnlyList<PartnerDefaultRow> Partners);

public sealed class ListEInvoiceMemoryHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<ListEInvoiceMemoryQuery, Result<EInvoiceMemory>>
{
    public async Task<Result<EInvoiceMemory>> HandleAsync(ListEInvoiceMemoryQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var mappings = await db.ItemMappings.AsNoTracking().ToListAsync(cancellationToken);
        var defaults = await db.PartnerImportDefaults.AsNoTracking().ToListAsync(cancellationToken);
        var partnerIds = mappings.Select(m => m.PartnerId).Concat(defaults.Select(d => d.PartnerId)).Distinct().ToList();
        var partners = await db.Partners.AsNoTracking().Where(p => partnerIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
        var accounts = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Number, cancellationToken);
        var itemIds = mappings.Where(m => m.ItemId != null).Select(m => m.ItemId!.Value).Distinct().ToList();
        var items = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, i => $"{i.Code} – {i.Name}", cancellationToken);

        return Result.Success(new EInvoiceMemory(
            mappings
                .Select(m => new ItemMappingRow(
                    m.Id, m.Direction, partners.GetValueOrDefault(m.PartnerId, string.Empty), m.KeyKind, m.Key, m.LastItemName, m.UnitKey,
                    m.ItemId, m.ItemId is { } id ? items.GetValueOrDefault(id) : null,
                    m.AccountId, accounts.GetValueOrDefault(m.AccountId, string.Empty), m.UnitFactor, m.LastUsedAt))
                .OrderBy(r => r.Direction).ThenBy(r => r.PartnerName).ThenBy(r => r.LastItemName)
                .ToList(),
            defaults
                .Select(d => new PartnerDefaultRow(
                    d.Id, d.Direction, partners.GetValueOrDefault(d.PartnerId, string.Empty),
                    d.SellerTaxCode == PartnerImportDefault.RetailTaxCode,
                    d.AccountId is { } id ? accounts.GetValueOrDefault(id) : null, d.Collapse))
                .OrderBy(r => r.Direction).ThenBy(r => r.PartnerName)
                .ToList()));
    }
}

public sealed record UpdateItemMappingCommand(Guid Id, Guid? ItemId, Guid AccountId, decimal UnitFactor);

public sealed class UpdateItemMappingHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer, IClock clock)
    : ICommandHandler<UpdateItemMappingCommand, Result>
{
    public async Task<Result> HandleAsync(UpdateItemMappingCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherUpdate) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        if (command.UnitFactor <= 0m)
        {
            return Result.Failure(new Error("einvoice.factor_invalid", EInvoiceTexts.FactorInvalid));
        }

        await using var db = dbFactory.Create();
        var mapping = await db.ItemMappings.SingleOrDefaultAsync(m => m.Id == command.Id, cancellationToken);
        if (mapping is null)
        {
            return Result.Failure(new Error("einvoice.memory_not_found", EInvoiceTexts.MemoryNotFound));
        }

        if (!await db.Accounts.AnyAsync(a => a.Id == command.AccountId, cancellationToken))
        {
            return Result.Failure(new Error("einvoice.account_required", EInvoiceTexts.AccountRequired));
        }

        if (command.ItemId is { } itemId && !await db.Items.AnyAsync(i => i.Id == itemId, cancellationToken))
        {
            return Result.Failure(new Error("item.not_found", EInvoiceTexts.ItemNotFound));
        }

        mapping.Remember(command.ItemId, command.AccountId, command.UnitFactor, mapping.LastItemName, clock.Now);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record DeleteEInvoiceMemoryCommand(Guid Id, bool IsPartnerDefault);

public sealed class DeleteEInvoiceMemoryHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<DeleteEInvoiceMemoryCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteEInvoiceMemoryCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherUpdate) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        var deleted = command.IsPartnerDefault
            ? await db.PartnerImportDefaults.Where(d => d.Id == command.Id).ExecuteDeleteAsync(cancellationToken)
            : await db.ItemMappings.Where(m => m.Id == command.Id).ExecuteDeleteAsync(cancellationToken);
        return deleted == 0 ? Result.Failure(new Error("einvoice.memory_not_found", EInvoiceTexts.MemoryNotFound)) : Result.Success();
    }
}

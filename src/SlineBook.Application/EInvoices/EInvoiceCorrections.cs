using SlineBook.Application.Accounts;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Invoices;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Common;
using SlineBook.Domain.EInvoices;
using SlineBook.Domain.Policies;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.EInvoices;

public enum EInvoiceCorrectionMode
{
    /// <summary>No voucher of the original invoice was found.</summary>
    PickOriginal = 1,

    /// <summary>The original vouchers can be swapped for new ones.</summary>
    Replace = 2,

    /// <summary>The replacement's original is locked or settled: only the difference is recorded.</summary>
    Difference = 3,

    /// <summary>Record what the adjustment takes away and adds.</summary>
    Post = 4,

    /// <summary>No money changes: the invoice is only tied to the original voucher.</summary>
    LinkOnly = 5,
}

/// <summary>A purchase or sales voucher that may be the one being corrected.</summary>
public sealed record EInvoiceOriginalVoucher(
    Guid Id, string Number, DateOnly PostingDate, string? InvoiceNo, decimal Total, bool IsPosted, bool IsMatched);

/// <summary>What the correcting invoice means for the books; nothing is saved by asking for it.</summary>
public sealed record EInvoiceCorrection(
    EInvoiceDto Invoice,
    bool IsReplacement,
    string? RelatedSeries,
    string? RelatedInvoiceNo,
    EInvoiceCorrectionMode Mode,
    IReadOnlyList<EInvoiceOriginalVoucher> Candidates,
    Guid? OriginalId,
    IReadOnlyList<Guid> ReplaceIds,
    EInvoiceCorrectionPart Decrease,
    EInvoiceCorrectionPart Increase,
    Guid? OriginalAccountId,
    DateOnly PostingDate,
    DateOnly? OriginalPeriod,
    bool IsDeductible,
    bool OriginalIsStock,
    bool PriorPeriod,
    bool OriginalUsesWarehouse);

public sealed record GetEInvoiceCorrectionQuery(Guid Id, Guid? OriginalId = null);

public sealed class GetEInvoiceCorrectionHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<GetEInvoiceCorrectionQuery, Result<EInvoiceCorrection>>
{
    private const int CandidateLimit = 200;

    private static readonly EInvoiceCorrectionPart Nothing = new([], []);

    public async Task<Result<EInvoiceCorrection>> HandleAsync(GetEInvoiceCorrectionQuery query, CancellationToken cancellationToken = default)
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

        if (!EInvoicePosting.CanCorrect(invoice.Relation, invoice.Issues))
        {
            return new Error("einvoice.manual_only", EInvoiceTexts.ManualOnly);
        }

        if (await db.EInvoiceVouchers.AnyAsync(l => l.EInvoiceId == invoice.Id, cancellationToken))
        {
            return new Error("einvoice.already_linked", EInvoiceTexts.AlreadyLinked);
        }

        var isSale = invoice.Direction == EInvoiceDirection.Sale;
        var type = isSale ? VoucherType.SalesInvoice : VoucherType.PurchaseInvoice;
        var number = invoice.RelatedInvoiceNo;

        // The original invoice in the inbox leads straight to its vouchers.
        var linked = number is null
            ? []
            : await db.EInvoiceVouchers.AsNoTracking()
                .Where(l => db.EInvoices.Any(o => o.Id == l.EInvoiceId && o.Id != invoice.Id && o.Direction == invoice.Direction
                    && o.SellerTaxCode == invoice.SellerTaxCode && o.BuyerTaxCode == invoice.BuyerTaxCode && o.InvoiceNo == number
                    && (invoice.RelatedSeries == null || o.Series == invoice.RelatedSeries)))
                .Select(l => l.VoucherId)
                .ToListAsync(cancellationToken);

        var taxCode = invoice.PartyTaxCode;
        var partnerIds = taxCode.Length > 0
            ? await db.Partners.AsNoTracking().Where(p => p.TaxCode == taxCode).Select(p => p.Id).ToListAsync(cancellationToken)
            : await db.PartnerImportDefaults.AsNoTracking()
                .Where(d => d.Direction == invoice.Direction && d.SellerTaxCode == Domain.EInvoices.PartnerImportDefault.RetailTaxCode)
                .Select(d => d.PartnerId)
                .ToListAsync(cancellationToken);
        var vouchers = await db.Vouchers.AsNoTracking().Include(v => v.Lines).Include(v => v.VatLines)
            .Where(v => v.Type == type && (linked.Contains(v.Id) || (v.PartnerId != null && partnerIds.Contains(v.PartnerId.Value))))
            .OrderByDescending(v => v.PostingDate).ThenByDescending(v => v.Number)
            .Take(CandidateLimit)
            .ToListAsync(cancellationToken);

        bool Matches(Voucher v) => linked.Contains(v.Id) || (number is not null && v.VatLines.Any(l =>
            EInvoice.NormalizeInvoiceNo(l.InvoiceNo) == number
            && (invoice.RelatedSeries is null || string.IsNullOrWhiteSpace(l.InvoiceSeries)
                || l.InvoiceSeries.Trim().EndsWith(invoice.RelatedSeries, StringComparison.OrdinalIgnoreCase))));

        var matched = vouchers.Where(Matches).ToList();
        var original = query.OriginalId is { } chosen
            ? vouchers.FirstOrDefault(v => v.Id == chosen)
            : matched.OrderByDescending(v => v.Status == VoucherStatus.Posted).ThenByDescending(v => v.TotalAmount).FirstOrDefault();
        var originals = original is null ? [] : matched.Contains(original) ? matched : [original];

        var candidates = vouchers
            .OrderByDescending(Matches)
            .Select(v => new EInvoiceOriginalVoucher(
                v.Id, v.Number, v.PostingDate, v.VatLines.Select(l => l.InvoiceNo).FirstOrDefault(n => n is not null),
                v.TotalAmount, v.Status == VoucherStatus.Posted, Matches(v)))
            .ToList();

        var isReplacement = invoice.Relation == EInvoiceRelation.Replacement;
        var lockDate = (await db.PeriodLock.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.LockDate;
        var postingDate = invoice.InvoiceDate;
        if (original is not null && original.PostingDate > postingDate)
        {
            postingDate = original.PostingDate;
        }

        if (lockDate is { } locked && postingDate <= locked)
        {
            postingDate = locked.AddDays(1);
        }

        var mode = EInvoiceCorrectionMode.PickOriginal;
        var decrease = Nothing;
        var increase = Nothing;
        try
        {
            if (original is not null)
            {
                if (isReplacement && await CanSwapAsync(db, originals, lockDate, cancellationToken))
                {
                    mode = EInvoiceCorrectionMode.Replace;
                }
                else
                {
                    (decrease, increase) = isReplacement
                        ? Difference(invoice, originals)
                        : EInvoiceCorrectionPosting.Split(Signed(invoice), invoice.Taxes.Select(t => ((string?)t.VatRateText, t.TaxAmount)).ToList());
                    var money = decrease.Lines.Count + increase.Lines.Count > 0;
                    mode = !money ? EInvoiceCorrectionMode.LinkOnly
                        : isReplacement ? EInvoiceCorrectionMode.Difference
                        : EInvoiceCorrectionMode.Post;
                }
            }
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }

        var mainLine = original?.Lines.Where(l => l.Kind == VoucherLineKind.Main).OrderBy(l => l.LineNo).FirstOrDefault();
        Guid? accountId = mainLine is null ? null : isSale ? mainLine.CreditAccountId : mainLine.DebitAccountId;
        var accountNumber = accountId is { } id
            ? await db.Accounts.AsNoTracking().Where(a => a.Id == id).Select(a => a.Number).SingleOrDefaultAsync(cancellationToken)
            : null;
        var originalVat = original?.VatLines.OrderBy(l => l.LineNo).FirstOrDefault();

        return Result.Success(new EInvoiceCorrection(
            GetEInvoiceHandler.ToDto(invoice),
            isReplacement,
            invoice.RelatedSeries,
            number,
            mode,
            candidates,
            original?.Id,
            mode == EInvoiceCorrectionMode.Replace ? originals.Select(v => v.Id).ToList() : [],
            decrease,
            increase,
            accountId,
            postingDate,
            originalVat?.FilingPeriodStart,
            originalVat?.IsDeductible ?? true,
            !isSale && accountNumber is not null && accountNumber.StartsWith("15", StringComparison.Ordinal) && accountNumber != "154",
            original is not null && original.PostingDate.Year < postingDate.Year,
            originals.Any(v => v.Lines.Any(l => l.Kind == VoucherLineKind.Main && l.WarehouseId != null))));
    }

    /// <summary>Vouchers can be swapped while none is locked, paid, settled or adjusted.</summary>
    private static async Task<bool> CanSwapAsync(IDatasetDbContext db, IReadOnlyList<Voucher> originals, DateOnly? lockDate, CancellationToken cancellationToken)
    {
        if (originals.Any(v => v.Status == VoucherStatus.Posted && lockDate is { } locked && v.PostingDate <= locked))
        {
            return false;
        }

        var ids = originals.Select(v => v.Id).ToList();

        // A voucher carrying other invoices as well cannot be swapped without losing them.
        if (originals.SelectMany(v => v.VatLines).Where(l => l.InvoiceNo != null)
                .Select(l => (EInvoice.NormalizeInvoiceNo(l.InvoiceNo), l.InvoiceDate)).Distinct().Count() > 1
            || await db.EInvoiceVouchers.Where(l => ids.Contains(l.VoucherId)).Select(l => l.EInvoiceId).Distinct().CountAsync(cancellationToken) > 1)
        {
            return false;
        }

        if (await db.Vouchers.AnyAsync(
            v => v.ParentVoucherId != null && ids.Contains(v.ParentVoucherId.Value) && (!v.IsAutoGenerated || v.Status == VoucherStatus.Posted),
            cancellationToken))
        {
            return false;
        }

        var entries = db.LedgerEntries.Where(e => ids.Contains(e.VoucherId)).Select(e => e.Id);
        return !await db.Settlements.AnyAsync(x => entries.Contains(x.IncreaseEntryId) || entries.Contains(x.DecreaseEntryId), cancellationToken);
    }

    private static List<EInvoiceSignedLine> Signed(EInvoice invoice) => invoice.Lines
        .Where(l => l.Nature != EInvoiceLineNature.Note)
        .Select(l => new EInvoiceSignedLine(
            l.LineNo, l.ItemName, l.Nature == EInvoiceLineNature.CommercialDiscount ? -Math.Abs(l.Amount) : l.Amount, l.VatRateText))
        .ToList();

    /// <summary>The replacement's figures less what the original vouchers recorded, rate by rate.</summary>
    private static (EInvoiceCorrectionPart Decrease, EInvoiceCorrectionPart Increase) Difference(EInvoice invoice, IReadOnlyList<Voucher> originals)
    {
        static string Text(VatCategory category, decimal percent) => category switch
        {
            VatCategory.Exempt => "KCT",
            VatCategory.NotDeclared => "KKKNT",
            _ => percent.ToString("0.##", CultureInfo.InvariantCulture) + "%",
        };

        static string Canonical(string? rate) => VatRateText.TryParse(rate, out var category, out var percent)
            ? Text(category, percent)
            : throw new DomainException("einvoice.line_without_rate", "Có dòng không xác định được thuế suất, hãy nhập tay hóa đơn này.");

        var soleRate = invoice.Taxes.Select(t => t.VatRateText).Distinct().ToList() is { Count: 1 } one ? one[0] : null;
        var goods = new Dictionary<string, decimal>();
        var tax = new Dictionary<string, decimal>();
        foreach (var line in EInvoicePosting.Lines(invoice.Lines, invoice.Taxes, invoice.TotalBeforeTax))
        {
            var rate = Canonical(line.VatRateText ?? soleRate);
            goods[rate] = goods.GetValueOrDefault(rate) + line.Amount;
        }

        foreach (var printed in invoice.Taxes)
        {
            var rate = Canonical(printed.VatRateText);
            tax[rate] = tax.GetValueOrDefault(rate) + printed.TaxAmount;
        }

        // Only what was booked for the replaced invoice: its voucher may carry other invoices too.
        var recorded = originals.SelectMany(v => v.VatLines).ToList();
        var replaced = EInvoice.NormalizeInvoiceNo(invoice.RelatedInvoiceNo);
        var own = recorded.Where(l => replaced.Length > 0 && EInvoice.NormalizeInvoiceNo(l.InvoiceNo) == replaced).ToList();
        foreach (var booked in own.Count > 0 ? own : recorded)
        {
            var rate = Text(booked.Category, booked.VatRatePercent);
            goods[rate] = goods.GetValueOrDefault(rate) - booked.GoodsAmount;
            tax[rate] = tax.GetValueOrDefault(rate) - booked.VatAmount;
        }

        var lines = goods.Where(g => g.Value != 0m)
            .Select((g, i) => new EInvoiceSignedLine(i + 1, string.Format(CultureInfo.InvariantCulture, EInvoiceTexts.DifferenceLine, invoice.InvoiceNo, g.Key), g.Value, g.Key))
            .ToList();
        return EInvoiceCorrectionPosting.Split(lines, tax.Where(t => goods.GetValueOrDefault(t.Key) != 0m || t.Value != 0m).Select(t => ((string?)t.Key, t.Value)).ToList());
    }
}

/// <summary>The account the user chose for one correction line; none lets the regime's deduction account apply.</summary>
public sealed record EInvoiceCorrectionAccount(bool IsDecrease, int LineNo, Guid? AccountId);

public sealed record CreateEInvoiceCorrectionCommand(
    Guid InvoiceId,
    Guid OriginalId,
    AdjustmentKind Reason,
    DateOnly PostingDate,
    bool UseOriginalPeriod,
    bool IsDeductible,
    IReadOnlyList<EInvoiceCorrectionAccount> Accounts);

/// <summary>
/// Makes the draft vouchers of an adjustment (ADR-061): a reduction voucher on the original for what goes down and a
/// purchase or sales voucher for what goes up, saved together. With no money the invoice is only tied to the original.
/// </summary>
public sealed class CreateEInvoiceCorrectionHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    ICurrentSession session,
    IClock clock,
    PostingAccountResolver resolver,
    AccountRuleStore accountRules) : ICommandHandler<CreateEInvoiceCorrectionCommand, Result<CreatedEInvoiceVouchers>>
{
    public async Task<Result<CreatedEInvoiceVouchers>> HandleAsync(CreateEInvoiceCorrectionCommand command, CancellationToken cancellationToken = default)
    {
        var read = await new GetEInvoiceCorrectionHandler(dbFactory, authorizer)
            .HandleAsync(new GetEInvoiceCorrectionQuery(command.InvoiceId, command.OriginalId), cancellationToken);
        if (read.IsFailure)
        {
            return read.Error!;
        }

        var correction = read.Value;
        if (correction.OriginalId != command.OriginalId
            || correction.Mode is not (EInvoiceCorrectionMode.Post or EInvoiceCorrectionMode.Difference or EInvoiceCorrectionMode.LinkOnly))
        {
            return new Error("einvoice.original_required", EInvoiceTexts.OriginalRequired);
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var original = await db.Vouchers.AsNoTracking().Include(v => v.Lines).SingleAsync(v => v.Id == command.OriginalId, cancellationToken);
            var numbers = new List<string>();
            if (correction.Mode == EInvoiceCorrectionMode.LinkOnly)
            {
                db.EInvoiceVouchers.Add(new EInvoiceVoucher(command.InvoiceId, original.Id, EInvoiceLinkKind.Linked));
                numbers.Add(original.Number);
            }
            else
            {
                var invoice = correction.Invoice;
                var isSale = original.Type == VoucherType.SalesInvoice;
                var direction = isSale ? VatDirection.Output : VatDirection.Input;
                var chosen = command.Accounts.ToDictionary(a => (a.IsDecrease, a.LineNo), a => a.AccountId);
                var period = await VatFilingPolicy.GetAsync(db, command.PostingDate, cancellationToken);
                var filing = command.UseOriginalPeriod && correction.OriginalPeriod is { } first
                    ? first
                    : VatFilingPeriods.StartOf(command.PostingDate, period);
                var series = invoice.Series.Length <= VatLine.SeriesMaxLength ? invoice.Series : invoice.Series[..VatLine.SeriesMaxLength];
                var taxCode = invoice.PartyTaxCode.Length > 0 ? invoice.PartyTaxCode : null;
                var description = string.Format(
                    CultureInfo.InvariantCulture, correction.IsReplacement ? EInvoiceTexts.ReplacementDescription : EInvoiceTexts.AdjustmentDescription,
                    invoice.InvoiceNo, correction.RelatedInvoiceNo ?? original.Number);
                var originalNumber = await db.Accounts.AsNoTracking().Where(a => a.Id == correction.OriginalAccountId).Select(a => a.Number).SingleAsync(cancellationToken);
                var isFixedAsset = !isSale && (await accountRules.LoadAsync(cancellationToken)).AllowsPurchase(originalNumber, TradeKind.Goods, true);
                List<VatLineInput> VatOf(EInvoiceCorrectionPart part) => part.Vat
                    .Select(s => new VatLineInput(
                        direction, s.GoodsAmount, s.Percent, s.VatAmount, s.IsManual, isSale || command.IsDeductible,
                        series, invoice.InvoiceNo, invoice.InvoiceDate, taxCode, filing, Category: s.Category))
                    .ToList();
                static string Cut(string text) => text.Length <= VoucherLine.DescriptionMaxLength ? text : text[..VoucherLine.DescriptionMaxLength];

                if (correction.Decrease.Lines.Count > 0)
                {
                    var save = new SaveAdjustmentHandler(dbFactory, authorizer, session, clock, resolver);
                    var saved = await save.SaveInTransactionAsync(
                        db,
                        new SaveAdjustmentCommand(
                            null, isSale ? VoucherType.SalesAdjustment : VoucherType.PurchaseAdjustment, null,
                            command.PostingDate, command.PostingDate, invoice.InvoiceDate, original.Id, command.Reason, description,
                            correction.Decrease.Lines
                                .Select(l => new AdjustmentLineInput(
                                    chosen.GetValueOrDefault((true, l.LineNo)) ?? (isSale ? null : correction.OriginalAccountId), l.Amount, Cut(l.Name), CreateEInvoiceVouchersHandler.KeyOf(l.VatRateText)))
                                .ToList(),
                            VatOf(correction.Decrease),
                            isFixedAsset),
                        cancellationToken);
                    if (saved.IsFailure)
                    {
                        return saved.Error!;
                    }

                    db.EInvoiceVouchers.Add(new EInvoiceVoucher(command.InvoiceId, saved.Value.Id, EInvoiceLinkKind.Generated));
                    numbers.Add(saved.Value.Number);
                }

                if (correction.Increase.Lines.Count > 0)
                {
                    var save = new SaveInvoiceHandler(dbFactory, authorizer, session, clock, resolver, accountRules);
                    var saved = await save.SaveInTransactionAsync(
                        db,
                        new SaveInvoiceCommand(
                            null, original.Type, null, command.PostingDate, command.PostingDate, invoice.InvoiceDate, original.PartnerId!.Value, description,
                            correction.Increase.Lines
                                .Select(l => new InvoiceLineInput(
                                    chosen.GetValueOrDefault((false, l.LineNo)) ?? correction.OriginalAccountId!.Value, l.Amount, Cut(l.Name),
                                    ItemName: Cut(l.Name).Length <= VoucherLine.ItemNameMaxLength ? Cut(l.Name) : l.Name[..VoucherLine.ItemNameMaxLength],
                                    VatKey: CreateEInvoiceVouchersHandler.KeyOf(l.VatRateText)))
                                .ToList(),
                            VatOf(correction.Increase),
                            IsFixedAsset: isFixedAsset,
                            TradeKind: original.TradeKind ?? TradeKind.Goods,
                            // A replacement keeps the due date typed on the invoice it replaces, unless it is now too early.
                            DueDate: correction.IsReplacement && original.DueDate >= invoice.InvoiceDate ? original.DueDate : null),
                        cancellationToken);
                    if (saved.IsFailure)
                    {
                        return saved.Error!;
                    }

                    db.EInvoiceVouchers.Add(new EInvoiceVoucher(command.InvoiceId, saved.Value.Invoice.Id, EInvoiceLinkKind.Generated));
                    numbers.Add(saved.Value.Invoice.Number);
                }
            }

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
            return new Error("voucher.number_taken", VoucherTexts.NumberTaken);
        }
    }
}

/// <summary>Swaps the vouchers of a replaced invoice for new drafts made from its replacement.</summary>
public sealed record ReplaceEInvoiceVouchersCommand(CreateEInvoiceVouchersCommand Create, IReadOnlyList<Guid> VoucherIds);

public sealed class ReplaceEInvoiceVouchersHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    ICommandHandler<UnpostVoucherCommand, Result> unpost,
    ICommandHandler<DeleteVoucherCommand, Result> delete,
    ICommandHandler<CreateEInvoiceVouchersCommand, Result<CreatedEInvoiceVouchers>> create)
    : ICommandHandler<ReplaceEInvoiceVouchersCommand, Result<CreatedEInvoiceVouchers>>
{
    public async Task<Result<CreatedEInvoiceVouchers>> HandleAsync(ReplaceEInvoiceVouchersCommand command, CancellationToken cancellationToken = default)
    {
        // Everything is checked before anything changes.
        if (authorizer.Require(PermissionCodes.VoucherDelete) is { } noDelete)
        {
            return noDelete;
        }

        await using var db = dbFactory.Create();
        var posted = await db.Vouchers.AsNoTracking()
            .Where(v => command.VoucherIds.Contains(v.Id) && v.Status == VoucherStatus.Posted)
            .Select(v => v.Id)
            .ToListAsync(cancellationToken);

        // Unposting first: if it is refused nothing has changed, and if the new vouchers fail the old ones are drafts.
        foreach (var id in posted)
        {
            var undone = await unpost.HandleAsync(new UnpostVoucherCommand(id), cancellationToken);
            if (undone.IsFailure)
            {
                return undone.Error!;
            }
        }

        var made = await create.HandleAsync(command.Create with { AsReplacement = true }, cancellationToken);
        if (made.IsFailure)
        {
            return posted.Count == 0 ? made.Error! : new Error(made.Error!.Code, made.Error.Message + " " + EInvoiceTexts.OldLeftUnposted);
        }

        foreach (var id in command.VoucherIds)
        {
            var removed = await delete.HandleAsync(new DeleteVoucherCommand(id), cancellationToken);
            if (removed.IsFailure)
            {
                return new Error(removed.Error!.Code, string.Format(CultureInfo.InvariantCulture, EInvoiceTexts.OldNotDeleted, string.Join(", ", made.Value.Numbers), removed.Error.Message));
            }
        }

        return made;
    }
}

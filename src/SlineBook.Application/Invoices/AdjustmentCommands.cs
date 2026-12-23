using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Common;
using SlineBook.Domain.Policies;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Invoices;

/// <summary>
/// One line of an adjustment. A null account means: for a purchase the account of the original invoice's first line;
/// for a sale the revenue-deduction account of the reason (521x, or 511 under TT133).
/// <para><see cref="SourceLineId"/> (returns, and purchase allowances or discounts) is the line of the original invoice
/// the adjustment is about: the goods, unit and warehouse then come from that line. On a return <see cref="Quantity"/> says
/// how many go back, at the price of that line; an allowance or discount has only an amount.</para>
/// </summary>
public sealed record AdjustmentLineInput(
    Guid? AccountId, decimal Amount, string? Description = null, string? VatKey = null, Guid? SourceLineId = null, decimal? Quantity = null);

/// <summary>
/// Saves a draft return, trade discount or allowance of a posted invoice (cases M9 and B7): a purchase adjustment is
/// <c>Nợ 331 / Có TK hàng, chi phí, Có 133x</c>, a sales adjustment is <c>Nợ giảm trừ doanh thu, Nợ 3331 / Có 131</c>.
/// Amounts are positive; the voucher type says they reduce. Posting settles it against the original invoice.
/// </summary>
public sealed record SaveAdjustmentCommand(
    Guid? Id,
    VoucherType Type,
    string? Number,
    DateOnly VoucherDate,
    DateOnly PostingDate,
    DateOnly? InvoiceDate,
    Guid OriginalInvoiceId,
    AdjustmentKind Kind,
    string? Description,
    IReadOnlyList<AdjustmentLineInput> Lines,
    IReadOnlyList<VatLineInput> VatLines,
    bool IsFixedAsset = false,
    uint RowVersion = 0);

public sealed class SaveAdjustmentHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    ICurrentSession session,
    IClock clock,
    PostingAccountResolver resolver) : ICommandHandler<SaveAdjustmentCommand, Result<SavedVoucher>>
{
    public async Task<Result<SavedVoucher>> HandleAsync(SaveAdjustmentCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(command.Id is null ? PermissionCodes.VoucherCreate : PermissionCodes.VoucherUpdate) is { } forbidden)
        {
            return forbidden;
        }

        if (command.Type is not (VoucherType.PurchaseAdjustment or VoucherType.SalesAdjustment))
        {
            return new Error("adjustment.type_invalid", VoucherTexts.AdjustmentTypeInvalid);
        }

        var vietnamese = CultureInfo.GetCultureInfo("vi-VN");
        if (command.Lines.Count == 0)
        {
            return new Error("invoice.no_lines", VoucherTexts.InvoiceNoLines);
        }

        for (var i = 0; i < command.Lines.Count; i++)
        {
            if (command.Lines[i].Amount <= 0m)
            {
                return new Error("invoice.line_invalid", string.Format(vietnamese, VoucherTexts.InvoiceLineInvalid, i + 1));
            }
        }

        var isPurchase = command.Type == VoucherType.PurchaseAdjustment;
        var direction = isPurchase ? VatDirection.Input : VatDirection.Output;
        for (var i = 0; i < command.VatLines.Count; i++)
        {
            if (command.VatLines[i].Direction != direction)
            {
                return new Error("invoice.vat_direction", string.Format(vietnamese, VoucherTexts.VatDirectionMismatch, i + 1));
            }
        }

        var goods = command.Lines.Sum(l => l.Amount);
        var taxedGoods = command.VatLines.Sum(v => v.GoodsAmount);
        if (command.VatLines.Count > 0 && taxedGoods != goods)
        {
            return new Error("invoice.vat_goods_mismatch", string.Format(vietnamese, VoucherTexts.VatGoodsMismatch, taxedGoods, goods));
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var saved = await SaveInTransactionAsync(db, command, cancellationToken);
            if (saved.IsFailure)
            {
                return saved.Error!;
            }

            await transaction.CommitAsync(cancellationToken);
            return Result.Success(new SavedVoucher(saved.Value.Id, saved.Value.Number, saved.Value.RowVersion));
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new Error("concurrency", AppMessages.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            return new Error("voucher.number_taken", VoucherTexts.NumberTaken);
        }
    }

    /// <summary>Saves inside the caller's transaction. The caller has checked permissions and the input.</summary>
    internal async Task<Result<Voucher>> SaveInTransactionAsync(
        IDatasetDbContext db, SaveAdjustmentCommand command, CancellationToken cancellationToken)
    {
            var vietnamese = CultureInfo.GetCultureInfo("vi-VN");
            var isPurchase = command.Type == VoucherType.PurchaseAdjustment;
            var originalType = isPurchase ? VoucherType.PurchaseInvoice : VoucherType.SalesInvoice;
            var original = await db.Vouchers.AsNoTracking().Include(v => v.Lines)
                .SingleOrDefaultAsync(v => v.Id == command.OriginalInvoiceId && v.Type == originalType, cancellationToken);
            if (original is null || original.Status != VoucherStatus.Posted)
            {
                return new Error("adjustment.original_invalid", VoucherTexts.AdjustmentOriginalInvalid);
            }

            if (command.PostingDate < original.PostingDate)
            {
                return new Error("adjustment.before_original", VoucherTexts.AdjustmentBeforeOriginal);
            }

            var roles = new List<PostingRole> { isPurchase ? PostingRole.PayableSupplier : PostingRole.ReceivableCustomer };
            var vatRole = isPurchase ? (command.IsFixedAsset ? PostingRole.VatInputFixedAsset : PostingRole.VatInputGoods) : PostingRole.VatOutput;
            if (command.VatLines.Count > 0)
            {
                roles.Add(vatRole);
            }

            var accounts = await resolver.ResolveAsync(db, command.PostingDate, roles, cancellationToken);
            if (accounts.IsFailure)
            {
                return accounts.Error!;
            }

            var originalLine = original.Lines.Where(l => l.Kind == VoucherLineKind.Main).OrderBy(l => l.LineNo).First();
            var originalAccount = isPurchase ? originalLine.DebitAccountId : originalLine.CreditAccountId;
            Guid fallback = originalAccount;
            var fallbackIsSaleAccount = false;
            // A correction of a wrong invoice goes straight back to the account the sale used (ADR-061).
            if (!isPurchase && command.Kind != AdjustmentKind.Correction && command.Lines.Any(l => l.AccountId is null))
            {
                var role = command.Kind switch
                {
                    AdjustmentKind.Discount => PostingRole.RevenueDiscount,
                    AdjustmentKind.Return => PostingRole.RevenueReturns,
                    _ => PostingRole.RevenueAllowance,
                };
                var deduction = await resolver.ResolveAsync(db, command.PostingDate, [role], cancellationToken);
                if (deduction.IsSuccess)
                {
                    fallback = deduction.Value[role];
                }
                else
                {
                    // TT133 books deductions straight to 511: when 511 has children, use the child the sale used.
                    var number = await db.Accounts.AsNoTracking().Where(a => a.Id == originalAccount).Select(a => a.Number).SingleAsync(cancellationToken);
                    var defaultNumber = resolver.DefaultNumber(role);
                    if (defaultNumber is null || !number.StartsWith(defaultNumber, StringComparison.Ordinal))
                    {
                        return deduction.Error!;
                    }

                    fallbackIsSaleAccount = true;
                }
            }

            var debt = accounts.Value[roles[0]];
            var isReturn = command.Kind == AdjustmentKind.Return;
            var sources = await SourceLinesAsync(db, command, original, cancellationToken);
            if (sources.IsFailure)
            {
                return sources.Error!;
            }

            var lines = new List<VoucherLineInput>();
            foreach (var l in command.Lines)
            {
                if (l.SourceLineId is { } sourceId)
                {
                    var source = sources.Value[sourceId];
                    if (!isPurchase)
                    {
                        // The account stays the revenue-deduction side; under TT133 each line reduces the 511 its sale used.
                        var deducted = l.AccountId ?? (fallbackIsSaleAccount ? source.CreditAccountId : fallback);
                        lines.Add(new VoucherLineInput(
                            deducted, debt, l.Amount, original.PartnerId, source.ItemId, Description: l.Description,
                            ItemName: source.ItemName, Quantity: l.Quantity, UnitPrice: source.UnitPrice, UnitName: source.UnitName,
                            WarehouseId: source.WarehouseId, VatKey: l.VatKey, SourceLineId: sourceId));
                        continue;
                    }

                    // Goods received into stock go back off the account they were received on.
                    var credit = source.WarehouseId is null ? l.AccountId ?? source.DebitAccountId : source.DebitAccountId;
                    lines.Add(new VoucherLineInput(
                        debt, credit, l.Amount, original.PartnerId, source.ItemId, Description: l.Description,
                        ItemName: source.ItemName, Quantity: isReturn ? l.Quantity : null, UnitPrice: isReturn ? source.UnitPrice : null,
                        UnitName: source.UnitName,
                        WarehouseId: source.WarehouseId, VatKey: l.VatKey, SourceLineId: sourceId));
                    continue;
                }

                var account = l.AccountId ?? fallback;
                lines.Add(isPurchase
                    ? new VoucherLineInput(debt, account, l.Amount, original.PartnerId, Description: l.Description, VatKey: l.VatKey)
                    : new VoucherLineInput(account, debt, l.Amount, original.PartnerId, Description: l.Description, VatKey: l.VatKey));
            }

            // Non-deductible tax comes back out of the accounts the goods lines are credited to.
            var goodsLines = isPurchase ? lines.Select(x => (x.CreditAccountId, x.Amount, x.VatKey)).ToList() : [];

            var vatLines = await PrepareVatLinesAsync(db, command, original.PartnerId, cancellationToken);
            for (var i = 0; i < vatLines.Count; i++)
            {
                var vat = vatLines[i];
                var amount = vat.IsVatAmountManual ? vat.VatAmount : MoneyRounding.PercentOf(vat.GoodsAmount, vat.VatRatePercent, 0);
                if (amount <= 0m)
                {
                    continue;
                }

                // Tax that was not claimed went to cost on the purchase, so it comes back out of cost (ADR-063).
                var key = VatCost.KeyOf(vat.Category, vat.VatRatePercent);
                if (!isPurchase)
                {
                    lines.Add(new VoucherLineInput(accounts.Value[vatRole], debt, amount, original.PartnerId, Kind: VoucherLineKind.Tax, VatLineNo: i + 1, VatKey: key));
                    continue;
                }

                var credits = vat.IsDeductible
                    ? [(AccountId: accounts.Value[vatRole], Amount: amount)]
                    : VatCost.Split(amount, key, goodsLines);
                foreach (var credit in credits)
                {
                    lines.Add(new VoucherLineInput(debt, credit.AccountId, credit.Amount, original.PartnerId, Kind: VoucherLineKind.Tax, VatLineNo: i + 1, VatKey: key));
                }
            }

            var others = await db.Vouchers.AsNoTracking()
                .Where(v => v.ParentVoucherId == original.Id && v.Type == command.Type && v.Id != command.Id)
                .SumAsync(v => v.TotalAmount, cancellationToken);
            if (others + lines.Sum(l => l.Amount) > original.TotalAmount)
            {
                return new Error("adjustment.exceeds_original", string.Format(vietnamese, VoucherTexts.AdjustmentExceedsOriginal, original.TotalAmount - others));
            }

            var header = new VoucherHeader(command.VoucherDate, command.PostingDate, command.InvoiceDate, original.PartnerId, command.Description);
            var save = new SaveVoucherCommand(command.Id, command.Type, command.Number, header, lines, command.RowVersion, vatLines);
            var staged = await SaveVoucherHandler.StageAsync(db, save, session.User?.UserName, clock.Now, cancellationToken);
            if (staged.IsFailure)
            {
                return staged.Error!;
            }

            staged.Value.LinkOriginal(original.Id, command.Kind);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(staged.Value);
    }

    /// <summary>
    /// The lines of the original invoice that the command's lines point to, by id, after checking that each may be returned
    /// in the quantity asked, or reduced by the amount asked. Drafts of other adjustments count too, so two vouchers cannot
    /// claim the same goods.
    /// </summary>
    private static async Task<Result<Dictionary<Guid, VoucherLine>>> SourceLinesAsync(
        IDatasetDbContext db, SaveAdjustmentCommand command, Voucher original, CancellationToken cancellationToken)
    {
        if (command.Lines.All(l => l.SourceLineId is null))
        {
            return Result.Success(new Dictionary<Guid, VoucherLine>());
        }

        var isReturn = command.Kind == AdjustmentKind.Return;
        if (!isReturn && !(command.Type == VoucherType.PurchaseAdjustment && command.Kind is AdjustmentKind.Allowance or AdjustmentKind.Discount))
        {
            return new Error("adjustment.source_not_allowed", VoucherTexts.AdjustmentSourceNotAllowed);
        }

        var vietnamese = CultureInfo.GetCultureInfo("vi-VN");
        var sources = original.Lines
            .Where(l => l.Kind == VoucherLineKind.Main && l.Quantity is > 0m)
            .ToDictionary(l => l.Id);
        var taken = isReturn ? await ReturnedQuantities.OfAsync(db, original.Id, command.Id, cancellationToken) : [];
        var reduced = isReturn ? [] : await ReducedAmountsAsync(db, original.Id, command.Id, cancellationToken);
        var asked = new Dictionary<Guid, decimal>();
        for (var i = 0; i < command.Lines.Count; i++)
        {
            var line = command.Lines[i];
            if (line.SourceLineId is not { } sourceId)
            {
                continue;
            }

            if (!sources.TryGetValue(sourceId, out var source))
            {
                return new Error("adjustment.source_invalid", string.Format(vietnamese, VoucherTexts.AdjustmentSourceInvalid, i + 1));
            }

            if (!isReturn)
            {
                var room = source.Amount - reduced.GetValueOrDefault(sourceId) - asked.GetValueOrDefault(sourceId);
                if (line.Amount > room)
                {
                    return new Error("adjustment.amount_exceeds", string.Format(vietnamese, VoucherTexts.AdjustmentAmountTooMuch, i + 1, Math.Max(room, 0m)));
                }

                asked[sourceId] = asked.GetValueOrDefault(sourceId) + line.Amount;
                continue;
            }

            if (line.Quantity is not > 0m)
            {
                return new Error("adjustment.quantity_required", string.Format(vietnamese, VoucherTexts.AdjustmentReturnQuantityRequired, i + 1));
            }

            var left = source.Quantity!.Value - taken.GetValueOrDefault(sourceId) - asked.GetValueOrDefault(sourceId);
            if (line.Quantity.Value > left)
            {
                return new Error(
                    "adjustment.quantity_exceeds",
                    string.Format(vietnamese, VoucherTexts.AdjustmentReturnTooMany, i + 1, source.ItemName ?? source.Description, Math.Max(left, 0m)));
            }

            asked[sourceId] = asked.GetValueOrDefault(sourceId) + line.Quantity.Value;
        }

        return Result.Success(sources);
    }

    /// <summary>Amount already taken off each line of an original invoice by its other adjustments, drafts included.</summary>
    private static async Task<Dictionary<Guid, decimal>> ReducedAmountsAsync(
        IDatasetDbContext db, Guid originalId, Guid? exceptId, CancellationToken cancellationToken)
    {
        var rows = await (
            from voucher in db.Vouchers.AsNoTracking()
            join line in db.VoucherLines.AsNoTracking() on voucher.Id equals line.VoucherId
            where voucher.ParentVoucherId == originalId && voucher.Type == VoucherType.PurchaseAdjustment
                && voucher.Id != exceptId && line.SourceLineId != null
            select new { SourceLineId = line.SourceLineId!.Value, line.Amount }).ToListAsync(cancellationToken);
        return rows.GroupBy(r => r.SourceLineId).ToDictionary(g => g.Key, g => g.Sum(r => r.Amount));
    }

    private static async Task<IReadOnlyList<VatLineInput>> PrepareVatLinesAsync(IDatasetDbContext db, SaveAdjustmentCommand command, Guid? partnerId, CancellationToken cancellationToken)
    {
        if (command.VatLines.Count == 0)
        {
            return command.VatLines;
        }

        var period = await VatFilingPolicy.GetAsync(db, command.PostingDate, cancellationToken);
        var taxCode = await db.Partners.AsNoTracking().Where(p => p.Id == partnerId).Select(p => p.TaxCode).SingleOrDefaultAsync(cancellationToken);
        return command.VatLines.Select(v => v with
        {
            InvoiceDate = v.InvoiceDate ?? command.InvoiceDate,
            PartnerTaxCode = string.IsNullOrWhiteSpace(v.PartnerTaxCode) ? taxCode : v.PartnerTaxCode,
            FilingPeriodStart = v.FilingPeriodStart ?? VatFilingPeriods.StartOf(command.PostingDate, period),
        }).ToList();
    }
}

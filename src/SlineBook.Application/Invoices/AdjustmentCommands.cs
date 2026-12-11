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
/// </summary>
public sealed record AdjustmentLineInput(Guid? AccountId, decimal Amount, string? Description = null, string? VatKey = null);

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
                }
            }

            var debt = accounts.Value[roles[0]];
            var lines = new List<VoucherLineInput>();
            foreach (var l in command.Lines)
            {
                var account = l.AccountId ?? fallback;
                lines.Add(isPurchase
                    ? new VoucherLineInput(debt, account, l.Amount, original.PartnerId, Description: l.Description, VatKey: l.VatKey)
                    : new VoucherLineInput(account, debt, l.Amount, original.PartnerId, Description: l.Description, VatKey: l.VatKey));
            }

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
                    : VatCost.Split(amount, key, command.Lines.Select(l => (l.AccountId ?? originalAccount, l.Amount, l.VatKey)).ToList());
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

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Common;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Invoices;

/// <summary>
/// Chiết khấu thanh toán from the settlement grid (M10, B8): books <c>Nợ 331 / Có 515</c> (received from a supplier)
/// or <c>Nợ 635 / Có 131</c> (given to a customer) as a posted voucher and settles the chosen debt entry with it.
/// To undo: remove the settlement, then unpost and delete the voucher.
/// </summary>
public sealed record ApplyPaymentDiscountCommand(Guid IncreaseEntryId, decimal Amount, DateOnly Date);

public sealed class ApplyPaymentDiscountHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    ICurrentSession session,
    IClock clock,
    PostingAccountResolver resolver) : ICommandHandler<ApplyPaymentDiscountCommand, Result<SavedVoucher>>
{
    public async Task<Result<SavedVoucher>> HandleAsync(ApplyPaymentDiscountCommand command, CancellationToken cancellationToken = default)
    {
        if ((authorizer.Require(PermissionCodes.SettlementManage)
            ?? authorizer.Require(PermissionCodes.VoucherCreate)
            ?? authorizer.Require(PermissionCodes.VoucherPost)) is { } forbidden)
        {
            return forbidden;
        }

        if (command.Amount <= 0m)
        {
            return new Error("discount.amount_invalid", VoucherTexts.DiscountAmountInvalid);
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var debtEntry = await db.LedgerEntries.AsNoTracking().SingleOrDefaultAsync(e => e.Id == command.IncreaseEntryId, cancellationToken);
            var account = debtEntry is null ? null : await db.Accounts.AsNoTracking().SingleAsync(a => a.Id == debtEntry.AccountId, cancellationToken);
            var isPayable = account?.Number.StartsWith("331", StringComparison.Ordinal) == true;
            var isReceivable = account?.Number.StartsWith("131", StringComparison.Ordinal) == true;
            if (debtEntry?.PartnerId is null
                || !((isPayable && debtEntry.Side == LedgerSide.Credit) || (isReceivable && debtEntry.Side == LedgerSide.Debit)))
            {
                return new Error("discount.entry_invalid", VoucherTexts.DiscountEntryInvalid);
            }

            var settled = await db.Settlements.Where(x => x.IncreaseEntryId == debtEntry.Id).SumAsync(x => x.Amount, cancellationToken);
            var open = debtEntry.Amount - settled;
            if (command.Amount > open)
            {
                return new Error("discount.exceeds_open", string.Format(CultureInfo.GetCultureInfo("vi-VN"), VoucherTexts.DiscountExceedsOpen, open));
            }

            if (command.Date < debtEntry.PostingDate)
            {
                return new Error("discount.before_debt", VoucherTexts.DiscountBeforeDebt);
            }

            var role = isPayable ? PostingRole.PaymentDiscountReceived : PostingRole.PaymentDiscountGiven;
            var accounts = await resolver.ResolveAsync(db, command.Date, [role], cancellationToken);
            if (accounts.IsFailure)
            {
                return accounts.Error!;
            }

            var description = VoucherTexts.DiscountDescription;
            var line = isPayable
                ? new VoucherLineInput(debtEntry.AccountId, accounts.Value[role], command.Amount, debtEntry.PartnerId, Description: description)
                : new VoucherLineInput(accounts.Value[role], debtEntry.AccountId, command.Amount, debtEntry.PartnerId, Description: description);
            var header = new VoucherHeader(command.Date, command.Date, PartnerId: debtEntry.PartnerId, Description: description);
            var staged = await SaveVoucherHandler.StageAsync(
                db, new SaveVoucherCommand(null, VoucherType.General, null, header, [line]), session.User?.UserName, clock.Now, cancellationToken);
            if (staged.IsFailure)
            {
                return staged.Error!;
            }

            var voucher = staged.Value;
            var allAccounts = await db.Accounts.AsNoTracking().ToListAsync(cancellationToken);
            var partners = await db.Partners.AsNoTracking()
                .Where(p => p.Id == debtEntry.PartnerId)
                .Select(p => new PartnerState(p.Id, p.Code, p.IsActive))
                .ToDictionaryAsync(p => p.Id, cancellationToken);
            var lockDate = (await db.PeriodLock.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.LockDate;
            var check = VoucherPostingChecker.Check(voucher, new VoucherCheckContext(allAccounts, [], partners, lockDate));
            if (!check.CanPost)
            {
                return new Error(check.Errors[0].Code, check.Errors[0].Message);
            }

            voucher.Post(clock.Now, session.User?.UserName);
            var entries = voucher.Lines.SelectMany(l => LedgerEntry.FromLine(voucher, l)).ToList();
            db.LedgerEntries.AddRange(entries);
            var decrease = entries.Single(e => e.AccountId == debtEntry.AccountId);
            db.Settlements.Add(Settlement.Create(
                debtEntry.PartnerId.Value, debtEntry.AccountId, debtEntry.Id, decrease.Id, command.Amount, command.Date, SettlementKind.PaymentDiscount));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success(new SavedVoucher(voucher.Id, voucher.Number, voucher.RowVersion));
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }
    }
}

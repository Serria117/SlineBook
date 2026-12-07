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
/// What closing the VAT of the period containing <see cref="Date"/> would offset: the balances of 133x and 3331 at
/// the end of the period (so amounts carried from earlier periods are included).
/// </summary>
public sealed record GetVatClosingQuery(DateOnly Date);

public sealed record VatClosingVoucherDto(Guid Id, string Number, DateOnly PostingDate, decimal Amount, VoucherStatus Status);

public sealed record VatClosingDto(
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal InputBalance,
    decimal OutputBalance,
    decimal OffsetAmount,
    IReadOnlyList<VatClosingVoucherDto> Vouchers);

/// <summary>Books and posts <c>Nợ 33311 / Có 1331, 1332</c> for the period (ADR-040): the smaller of input and output tax.</summary>
public sealed record CloseVatCommand(DateOnly Date);

internal static class VatClosingCalculator
{
    public sealed record Amounts(DateOnly Start, DateOnly End, Guid OutputAccount, IReadOnlyList<(Guid Account, decimal Balance)> Inputs, decimal Output)
    {
        public decimal Input => Inputs.Sum(i => i.Balance);

        public decimal Offset => Math.Max(0m, Math.Min(Input, Output));
    }

    public static async Task<Result<Amounts>> ComputeAsync(IDatasetDbContext db, PostingAccountResolver resolver, DateOnly date, CancellationToken cancellationToken)
    {
        var period = await VatFilingPolicy.GetAsync(db, date, cancellationToken);
        var start = VatFilingPeriods.StartOf(date, period);
        var end = start.AddMonths(period == VatFilingPeriod.Monthly ? 1 : 3).AddDays(-1);

        var method = await db.AccountingPolicies.AsNoTracking()
            .Where(p => p.Kind == PolicyKind.VatMethod && p.EffectiveFrom <= end)
            .OrderByDescending(p => p.EffectiveFrom)
            .Select(p => p.Value)
            .FirstOrDefaultAsync(cancellationToken);
        if (method is not null && method != nameof(VatMethod.Deduction))
        {
            return new Error("vat_closing.direct_method", VoucherTexts.VatClosingDirectMethod);
        }

        PostingRole[] roles = [PostingRole.VatInputGoods, PostingRole.VatInputFixedAsset, PostingRole.VatOutput];
        var accounts = await resolver.ResolveAsync(db, end, roles, cancellationToken);
        if (accounts.IsFailure)
        {
            return accounts.Error!;
        }

        async Task<decimal> DebitBalanceAsync(Guid account) => await db.LedgerEntries
            .Where(e => e.AccountId == account && e.PostingDate <= end)
            .SumAsync(e => e.Side == LedgerSide.Debit ? e.Amount : -e.Amount, cancellationToken);

        var inputs = new List<(Guid, decimal)>();
        foreach (var account in new[] { accounts.Value[PostingRole.VatInputGoods], accounts.Value[PostingRole.VatInputFixedAsset] }.Distinct())
        {
            inputs.Add((account, Math.Max(0m, await DebitBalanceAsync(account))));
        }

        var outputAccount = accounts.Value[PostingRole.VatOutput];
        var output = Math.Max(0m, -await DebitBalanceAsync(outputAccount));
        return Result.Success(new Amounts(start, end, outputAccount, inputs, output));
    }
}

public sealed class GetVatClosingHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer, PostingAccountResolver resolver)
    : IQueryHandler<GetVatClosingQuery, Result<VatClosingDto>>
{
    public async Task<Result<VatClosingDto>> HandleAsync(GetVatClosingQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var computed = await VatClosingCalculator.ComputeAsync(db, resolver, query.Date, cancellationToken);
        if (computed.IsFailure)
        {
            return computed.Error!;
        }

        var amounts = computed.Value;
        var vouchers = await db.Vouchers.AsNoTracking()
            .Where(v => v.Type == VoucherType.VatClosing)
            .OrderByDescending(v => v.PostingDate)
            .Select(v => new VatClosingVoucherDto(v.Id, v.Number, v.PostingDate, v.TotalAmount, v.Status))
            .ToListAsync(cancellationToken);
        return Result.Success(new VatClosingDto(amounts.Start, amounts.End, amounts.Input, amounts.Output, amounts.Offset, vouchers));
    }
}

public sealed class CloseVatHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    ICurrentSession session,
    IClock clock,
    PostingAccountResolver resolver) : ICommandHandler<CloseVatCommand, Result<SavedVoucher>>
{
    public async Task<Result<SavedVoucher>> HandleAsync(CloseVatCommand command, CancellationToken cancellationToken = default)
    {
        if ((authorizer.Require(PermissionCodes.VoucherCreate) ?? authorizer.Require(PermissionCodes.VoucherPost)) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            // Serialises concurrent closings: both take the number sequence of this voucher type.
            await db.LockCodeSequenceAsync(Domain.Partners.CodeSequence.ForVoucher(VoucherType.VatClosing), cancellationToken);
            var computed = await VatClosingCalculator.ComputeAsync(db, resolver, command.Date, cancellationToken);
            if (computed.IsFailure)
            {
                return computed.Error!;
            }

            var amounts = computed.Value;
            // A closing of this or a later period already used these balances.
            var existing = await db.Vouchers.AsNoTracking()
                .Where(v => v.Type == VoucherType.VatClosing && v.PostingDate >= amounts.Start)
                .Select(v => v.Number)
                .FirstOrDefaultAsync(cancellationToken);
            if (existing is not null)
            {
                return new Error("vat_closing.exists", string.Format(CultureInfo.CurrentCulture, VoucherTexts.VatClosingExists, existing));
            }

            if (amounts.Offset <= 0m)
            {
                return new Error("vat_closing.nothing", VoucherTexts.VatClosingNothing);
            }

            var description = string.Format(CultureInfo.GetCultureInfo("vi-VN"), VoucherTexts.VatClosingDescription, amounts.Start, amounts.End);
            var lines = new List<VoucherLineInput>();
            var remaining = amounts.Offset;
            foreach (var (account, balance) in amounts.Inputs)
            {
                var amount = Math.Min(remaining, balance);
                if (amount > 0m)
                {
                    lines.Add(new VoucherLineInput(amounts.OutputAccount, account, amount, Description: description));
                    remaining -= amount;
                }
            }

            var header = new VoucherHeader(amounts.End, amounts.End, Description: description);
            var staged = await SaveVoucherHandler.StageAsync(
                db, new SaveVoucherCommand(null, VoucherType.VatClosing, null, header, lines), session.User?.UserName, clock.Now, cancellationToken);
            if (staged.IsFailure)
            {
                return staged.Error!;
            }

            var voucher = staged.Value;
            var accounts = await db.Accounts.AsNoTracking().ToListAsync(cancellationToken);
            var lockDate = (await db.PeriodLock.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.LockDate;
            var check = VoucherPostingChecker.Check(voucher, new VoucherCheckContext(accounts, [], new Dictionary<Guid, PartnerState>(), lockDate));
            if (!check.CanPost)
            {
                return new Error(check.Errors[0].Code, check.Errors[0].Message);
            }

            voucher.Post(clock.Now, session.User?.UserName);
            db.LedgerEntries.AddRange(voucher.Lines.SelectMany(l => LedgerEntry.FromLine(voucher, l)));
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

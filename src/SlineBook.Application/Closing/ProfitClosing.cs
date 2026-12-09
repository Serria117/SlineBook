using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Common;
using SlineBook.Domain.Partners;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Closing;

/// <summary>What closing the period ending <see cref="To"/> would book.</summary>
public sealed record GetProfitClosingQuery(DateOnly From, DateOnly To);

public sealed record ClosingLineDto(string DebitAccount, string CreditAccount, decimal Amount);

public sealed record ClosingVoucherDto(Guid Id, VoucherType Type, string Number, DateOnly PostingDate, decimal Amount, VoucherStatus Status);

public sealed record ProfitClosingDto(IReadOnlyList<ClosingLineDto> Lines, decimal Profit, IReadOnlyList<ClosingVoucherDto> Vouchers);

/// <summary>Books and posts the profit and loss closing, dated the last day of the period.</summary>
public sealed record CloseProfitCommand(DateOnly From, DateOnly To);

/// <summary>Moves 4212 to 4211, dated the first day of the fiscal year (D3).</summary>
public sealed record CarryForwardProfitCommand(DateOnly YearStart);

public static class ProfitClosingMessages
{
    public const string PeriodInvalid = "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.";
    public const string Exists = "Đã có chứng từ kết chuyển {0} ngày bằng hoặc sau kỳ này; hủy chứng từ đó trước khi kết chuyển lại.";
    public const string Nothing = "Không có số dư doanh thu, chi phí để kết chuyển.";
    public const string AccountMissing = "Hệ thống tài khoản không có tài khoản {0}.";
    public const string Description = "Kết chuyển lãi lỗ kỳ {0:dd/MM/yyyy} - {1:dd/MM/yyyy}";
    public const string CarryDescription = "Chuyển lợi nhuận chưa phân phối năm trước sang 4211 ({0:dd/MM/yyyy})";
    public const string CarryExists = "Đã có chứng từ {0} chuyển lợi nhuận cho năm này.";
    public const string CarryNothing = "TK 4212 không có số dư đầu năm để chuyển.";
}

internal static class ProfitClosingCalculator
{
    public sealed record Computed(ProfitClosingPlan Plan, IReadOnlyDictionary<Guid, string> Numbers);

    public static async Task<Result<Computed>> ComputeAsync(IDatasetDbContext db, DateOnly to, CancellationToken cancellationToken)
    {
        var accounts = await db.Accounts.AsNoTracking().ToListAsync(cancellationToken);
        string[] roots = [.. ProfitClosingBuilder.IncomeRoots, .. ProfitClosingBuilder.ExpenseRoots, ProfitClosingBuilder.DeductionRoot, ProfitClosingBuilder.ResultRoot];
        var involved = accounts.Where(a => roots.Any(r => a.Number.StartsWith(r, StringComparison.Ordinal))).ToList();
        var ids = involved.Select(a => a.Id).ToList();
        var sums = await db.LedgerEntries
            .Where(e => ids.Contains(e.AccountId) && e.PostingDate <= to)
            .GroupBy(e => e.AccountId)
            .Select(g => new { g.Key, Balance = g.Sum(e => e.Side == LedgerSide.Debit ? e.Amount : -e.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Balance, cancellationToken);

        var result = ByNumber(accounts, ProfitClosingBuilder.ResultRoot);
        if (result is null)
        {
            return Missing(ProfitClosingBuilder.ResultRoot);
        }

        var profit = ByNumber(accounts, ProfitClosingBuilder.CurrentProfitRoot);
        if (profit is null)
        {
            return Missing(ProfitClosingBuilder.CurrentProfitRoot);
        }

        // Deductions without matching revenue go to the first posting account under 511.
        var salesAccount = involved
            .Where(a => a.IsActive && a.Number.StartsWith(ProfitClosingBuilder.SalesRoot, StringComparison.Ordinal))
            .Where(a => !accounts.Any(c => c.IsActive && c.ParentId == a.Id))
            .OrderBy(a => a.Number, StringComparer.Ordinal)
            .FirstOrDefault();
        var balances = involved.Where(a => sums.ContainsKey(a.Id)).Select(a => new ClosingBalance(a.Id, a.Number, sums[a.Id])).ToList();
        var plan = ProfitClosingBuilder.Build(balances, salesAccount?.Id, result.Id, profit.Id);
        return Result.Success(new Computed(plan, accounts.ToDictionary(a => a.Id, a => a.Number)));
    }

    public static Account? ByNumber(IReadOnlyList<Account> accounts, string number) => accounts.FirstOrDefault(a => a.Number == number);

    public static Error Missing(string number) =>
        new("closing.account_missing", string.Format(CultureInfo.CurrentCulture, ProfitClosingMessages.AccountMissing, number));
}

internal static class ClosingVoucherPoster
{
    /// <summary>Saves and posts a closing voucher inside the caller's transaction.</summary>
    public static async Task<Result<SavedVoucher>> PostAsync(
        IDatasetDbContext db, VoucherType type, DateOnly date, string description, IReadOnlyList<VoucherLineInput> lines,
        string? userName, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var header = new VoucherHeader(date, date, Description: description);
        var staged = await SaveVoucherHandler.StageAsync(db, new SaveVoucherCommand(null, type, null, header, lines), userName, now, cancellationToken);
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

        voucher.Post(now, userName);
        db.LedgerEntries.AddRange(voucher.Lines.SelectMany(l => LedgerEntry.FromLine(voucher, l)));
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success(new SavedVoucher(voucher.Id, voucher.Number, voucher.RowVersion));
    }
}

public sealed class GetProfitClosingHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<GetProfitClosingQuery, Result<ProfitClosingDto>>
{
    public async Task<Result<ProfitClosingDto>> HandleAsync(GetProfitClosingQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        if (query.From > query.To)
        {
            return new Error("closing.period", ProfitClosingMessages.PeriodInvalid);
        }

        await using var db = dbFactory.Create();
        var computed = await ProfitClosingCalculator.ComputeAsync(db, query.To, cancellationToken);
        if (computed.IsFailure)
        {
            return computed.Error!;
        }

        var (plan, numbers) = computed.Value;
        var vouchers = await db.Vouchers.AsNoTracking()
            .Where(v => v.Type == VoucherType.ProfitClosing || v.Type == VoucherType.ProfitCarryForward)
            .OrderByDescending(v => v.PostingDate)
            .Select(v => new ClosingVoucherDto(v.Id, v.Type, v.Number, v.PostingDate, v.TotalAmount, v.Status))
            .ToListAsync(cancellationToken);
        var lines = plan.Entries.Select(e => new ClosingLineDto(numbers[e.Debit], numbers[e.Credit], e.Amount)).ToList();
        return Result.Success(new ProfitClosingDto(lines, plan.Profit, vouchers));
    }
}

public sealed class CloseProfitHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer, ICurrentSession session, IClock clock)
    : ICommandHandler<CloseProfitCommand, Result<SavedVoucher>>
{
    public async Task<Result<SavedVoucher>> HandleAsync(CloseProfitCommand command, CancellationToken cancellationToken = default)
    {
        if ((authorizer.Require(PermissionCodes.VoucherCreate) ?? authorizer.Require(PermissionCodes.VoucherPost)) is { } forbidden)
        {
            return forbidden;
        }

        if (command.From > command.To)
        {
            return new Error("closing.period", ProfitClosingMessages.PeriodInvalid);
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            // Serialises concurrent closings.
            await db.LockCodeSequenceAsync(CodeSequence.ForVoucher(VoucherType.ProfitClosing), cancellationToken);
            var existing = await db.Vouchers.AsNoTracking()
                .Where(v => v.Type == VoucherType.ProfitClosing && v.PostingDate >= command.To)
                .Select(v => v.Number)
                .FirstOrDefaultAsync(cancellationToken);
            if (existing is not null)
            {
                return new Error("closing.exists", string.Format(CultureInfo.CurrentCulture, ProfitClosingMessages.Exists, existing));
            }

            var computed = await ProfitClosingCalculator.ComputeAsync(db, command.To, cancellationToken);
            if (computed.IsFailure)
            {
                return computed.Error!;
            }

            var entries = computed.Value.Plan.Entries;
            if (entries.Count == 0)
            {
                return new Error("closing.nothing", ProfitClosingMessages.Nothing);
            }

            var description = string.Format(CultureInfo.GetCultureInfo("vi-VN"), ProfitClosingMessages.Description, command.From, command.To);
            var lines = entries.Select(e => new VoucherLineInput(e.Debit, e.Credit, e.Amount, Description: description)).ToList();
            var posted = await ClosingVoucherPoster.PostAsync(
                db, VoucherType.ProfitClosing, command.To, description, lines, session.User?.UserName, clock.Now, cancellationToken);
            if (posted.IsSuccess)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return posted;
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }
    }
}

public sealed class CarryForwardProfitHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer, ICurrentSession session, IClock clock)
    : ICommandHandler<CarryForwardProfitCommand, Result<SavedVoucher>>
{
    public async Task<Result<SavedVoucher>> HandleAsync(CarryForwardProfitCommand command, CancellationToken cancellationToken = default)
    {
        if ((authorizer.Require(PermissionCodes.VoucherCreate) ?? authorizer.Require(PermissionCodes.VoucherPost)) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await db.LockCodeSequenceAsync(CodeSequence.ForVoucher(VoucherType.ProfitCarryForward), cancellationToken);
            var start = command.YearStart;
            var existing = await db.Vouchers.AsNoTracking()
                .Where(v => v.Type == VoucherType.ProfitCarryForward && v.PostingDate >= start)
                .Select(v => v.Number)
                .FirstOrDefaultAsync(cancellationToken);
            if (existing is not null)
            {
                return new Error("carry.exists", string.Format(CultureInfo.CurrentCulture, ProfitClosingMessages.CarryExists, existing));
            }

            var accounts = await db.Accounts.AsNoTracking().ToListAsync(cancellationToken);
            var current = ProfitClosingCalculator.ByNumber(accounts, ProfitClosingBuilder.CurrentProfitRoot);
            var prior = ProfitClosingCalculator.ByNumber(accounts, ProfitClosingBuilder.PriorProfitRoot);
            if (current is null || prior is null)
            {
                return ProfitClosingCalculator.Missing(current is null ? ProfitClosingBuilder.CurrentProfitRoot : ProfitClosingBuilder.PriorProfitRoot);
            }

            // The balance brought into the year: earlier entries, plus opening balances entered on that very day.
            var balance = await db.LedgerEntries
                .Where(e => e.AccountId == current.Id && (e.PostingDate < start || (e.IsOpening && e.PostingDate == start)))
                .SumAsync(e => e.Side == LedgerSide.Debit ? e.Amount : -e.Amount, cancellationToken);
            if (balance == 0m)
            {
                return new Error("carry.nothing", ProfitClosingMessages.CarryNothing);
            }

            var description = string.Format(CultureInfo.GetCultureInfo("vi-VN"), ProfitClosingMessages.CarryDescription, start);
            var line = balance < 0m
                ? new VoucherLineInput(current.Id, prior.Id, -balance, Description: description)
                : new VoucherLineInput(prior.Id, current.Id, balance, Description: description);
            var posted = await ClosingVoucherPoster.PostAsync(
                db, VoucherType.ProfitCarryForward, start, description, [line], session.User?.UserName, clock.Now, cancellationToken);
            if (posted.IsSuccess)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return posted;
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }
    }
}

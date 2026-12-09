using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Invoices;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Common;
using SlineBook.Domain.Datasets;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Closing;

/// <summary>The current lock date, its history and, when <see cref="Date"/> is given, the checks for locking up to it.</summary>
public sealed record GetPeriodLockQuery(DateOnly? Date);

/// <param name="Blocking">A blocking issue forbids locking; the others are warnings (D5).</param>
public sealed record LockIssue(bool Blocking, string Message);

public sealed record LockChangeDto(DateOnly? OldDate, DateOnly? NewDate, string? Reason, DateTimeOffset ChangedAt, string? ChangedBy);

public sealed record PeriodLockDto(DateOnly? LockDate, IReadOnlyList<LockIssue> Issues, IReadOnlyList<LockChangeDto> History);

/// <summary>A later date locks; an earlier date or none unlocks, which needs a reason.</summary>
public sealed record SetPeriodLockCommand(DateOnly? LockDate, string? Reason);

public static class PeriodLockMessages
{
    public const string Drafts = "Còn {0} chứng từ lưu tạm có ngày hạch toán đến {1:dd/MM/yyyy}: ghi sổ hoặc xóa trước khi khóa.";
    public const string Unbalanced = "Sổ cái lệch Nợ/Có {0:N0} tính đến ngày khóa.";
    public const string VatNotClosed = "Chưa kết chuyển hết thuế GTGT: còn bù trừ được {0:N0}.";
    public const string ProfitOpen = "Còn số dư chưa kết chuyển ở TK {0}.";
    public const string ProductionOpen = "TK {0} còn số dư: tính giá thành hoặc kiểm kê rồi kết chuyển bằng chứng từ nghiệp vụ khác.";
    public const string Unchanged = "Ngày khóa sổ không thay đổi.";
    public const string ReasonRequired = "Nhập lý do mở khóa sổ.";
}

internal static class PeriodLockChecker
{
    public static async Task<IReadOnlyList<LockIssue>> CheckAsync(
        IDatasetDbContext db, PostingAccountResolver resolver, DateOnly date, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.GetCultureInfo("vi-VN");
        var issues = new List<LockIssue>();

        var drafts = await db.Vouchers.CountAsync(v => v.Status == VoucherStatus.Draft && v.PostingDate <= date, cancellationToken);
        if (drafts > 0)
        {
            issues.Add(new LockIssue(true, string.Format(culture, PeriodLockMessages.Drafts, drafts, date)));
        }

        var sums = await db.LedgerEntries
            .Where(e => e.PostingDate <= date)
            .GroupBy(e => e.AccountId)
            .Select(g => new { g.Key, Balance = g.Sum(e => e.Side == LedgerSide.Debit ? e.Amount : -e.Amount) })
            .ToListAsync(cancellationToken);
        var difference = sums.Sum(s => s.Balance);
        if (difference != 0m)
        {
            issues.Add(new LockIssue(true, string.Format(culture, PeriodLockMessages.Unbalanced, Math.Abs(difference))));
        }

        // Direct-method units and charts without VAT posting roles have nothing to offset.
        var vat = await VatClosingCalculator.ComputeAsync(db, resolver, date, cancellationToken);
        if (vat.IsSuccess && vat.Value.Offset > 0m)
        {
            issues.Add(new LockIssue(false, string.Format(culture, PeriodLockMessages.VatNotClosed, vat.Value.Offset)));
        }

        var numbers = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Number, cancellationToken);
        var open = sums.Where(s => s.Balance != 0m).Select(s => numbers[s.Key]).Where(n => n[0] >= '5').Order(StringComparer.Ordinal).ToList();
        var production = open.Where(IsProduction).ToList();
        var profit = open.Where(n => !IsProduction(n)).ToList();
        if (profit.Count > 0)
        {
            issues.Add(new LockIssue(false, string.Format(culture, PeriodLockMessages.ProfitOpen, string.Join(", ", profit))));
        }

        if (production.Count > 0)
        {
            issues.Add(new LockIssue(false, string.Format(culture, PeriodLockMessages.ProductionOpen, string.Join(", ", production))));
        }

        return issues;
    }

    private static bool IsProduction(string number) =>
        number.StartsWith("62", StringComparison.Ordinal) || number.StartsWith("611", StringComparison.Ordinal)
        || number.StartsWith("631", StringComparison.Ordinal);
}

public sealed class GetPeriodLockHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer, PostingAccountResolver resolver)
    : IQueryHandler<GetPeriodLockQuery, Result<PeriodLockDto>>
{
    public async Task<Result<PeriodLockDto>> HandleAsync(GetPeriodLockQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var lockDate = (await db.PeriodLock.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.LockDate;
        var issues = query.Date is { } date ? await PeriodLockChecker.CheckAsync(db, resolver, date, cancellationToken) : [];
        var history = await db.PeriodLockChanges.AsNoTracking()
            .OrderByDescending(c => c.ChangedAt)
            .Select(c => new LockChangeDto(c.OldDate, c.NewDate, c.Reason, c.ChangedAt, c.ChangedBy))
            .ToListAsync(cancellationToken);
        return Result.Success(new PeriodLockDto(lockDate, issues, history));
    }
}

public sealed class SetPeriodLockHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    ICurrentSession session,
    IClock clock,
    PostingAccountResolver resolver) : ICommandHandler<SetPeriodLockCommand, Result>
{
    public async Task<Result> HandleAsync(SetPeriodLockCommand command, CancellationToken cancellationToken = default)
    {
        await using var db = dbFactory.Create();
        var row = await db.PeriodLock.SingleAsync(cancellationToken);
        var current = row.LockDate;
        if (current == command.LockDate)
        {
            return Result.Failure(new Error("period.unchanged", PeriodLockMessages.Unchanged));
        }

        var unlocking = current is not null && (command.LockDate is null || command.LockDate < current);
        if (authorizer.Require(unlocking ? PermissionCodes.PeriodUnlock : PermissionCodes.PeriodLock) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        if (unlocking && string.IsNullOrWhiteSpace(command.Reason))
        {
            return Result.Failure(new Error("period.reason_required", PeriodLockMessages.ReasonRequired));
        }

        if (!unlocking && command.LockDate is { } date)
        {
            var blocking = (await PeriodLockChecker.CheckAsync(db, resolver, date, cancellationToken)).FirstOrDefault(i => i.Blocking);
            if (blocking is not null)
            {
                return Result.Failure(new Error("period.blocked", blocking.Message));
            }
        }

        try
        {
            db.PeriodLockChanges.Add(new PeriodLockChange(current, command.LockDate, command.Reason, clock.Now, session.User?.UserName));
        }
        catch (DomainException ex)
        {
            return Result.Failure(new Error(ex.Code, ex.Message));
        }

        row.LockDate = command.LockDate;
        row.UpdatedAt = clock.Now;
        row.UpdatedBy = session.User?.UserName;
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

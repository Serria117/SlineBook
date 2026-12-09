using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Common;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Reports;

/// <param name="TwoSided">
/// Accounts that can carry either balance show debit and credit separately, per partner, instead of netting them (D6).
/// </param>
public sealed record GetTrialBalanceQuery(DateOnly From, DateOnly To, bool TwoSided);

public sealed record TrialBalanceRow(
    string Number,
    string Name,
    int Level,
    bool HasChildren,
    decimal OpeningDebit,
    decimal OpeningCredit,
    decimal PeriodDebit,
    decimal PeriodCredit,
    decimal ClosingDebit,
    decimal ClosingCredit);

/// <param name="Rows">Every account with a figure, in number order. Totals add up the level 1 rows only.</param>
public sealed record TrialBalance(IReadOnlyList<TrialBalanceRow> Rows, TrialBalanceRow Total)
{
    public bool IsBalanced => Total.OpeningDebit == Total.OpeningCredit
        && Total.PeriodDebit == Total.PeriodCredit
        && Total.ClosingDebit == Total.ClosingCredit;
}

/// <summary>Ledger sums of one account and partner. Balances are debit minus credit.</summary>
public sealed record TrialBalanceSum(Guid AccountId, Guid? PartnerId, decimal Opening, decimal Debit, decimal Credit);

public static class TrialBalanceBuilder
{
    public static TrialBalance Build(IReadOnlyList<Account> accounts, IReadOnlyList<TrialBalanceSum> sums, bool twoSided)
    {
        var byId = accounts.ToDictionary(a => a.Id);
        var parents = accounts.Where(a => a.ParentId is not null).Select(a => a.ParentId!.Value).ToHashSet();

        // Each sum counts for its account and every account above it.
        var subtree = new Dictionary<Guid, List<TrialBalanceSum>>();
        foreach (var sum in sums)
        {
            for (Guid? id = sum.AccountId; id is { } current && byId.TryGetValue(current, out var account); id = account.ParentId)
            {
                if (!subtree.TryGetValue(current, out var list))
                {
                    subtree[current] = list = [];
                }

                list.Add(sum);
            }
        }

        var rows = new List<TrialBalanceRow>();
        foreach (var account in accounts.OrderBy(a => a.Number, StringComparer.Ordinal))
        {
            if (!subtree.TryGetValue(account.Id, out var own))
            {
                continue;
            }

            var split = twoSided && account.BalanceNature == BalanceNature.Both;
            var (openingDebit, openingCredit) = Sides(own, s => s.Opening, split);
            var (closingDebit, closingCredit) = Sides(own, s => s.Opening + s.Debit - s.Credit, split);
            var row = new TrialBalanceRow(
                account.Number, account.Name, account.Level, parents.Contains(account.Id),
                openingDebit, openingCredit, own.Sum(s => s.Debit), own.Sum(s => s.Credit), closingDebit, closingCredit);
            if (row.OpeningDebit != 0m || row.OpeningCredit != 0m || row.PeriodDebit != 0m || row.PeriodCredit != 0m
                || row.ClosingDebit != 0m || row.ClosingCredit != 0m)
            {
                rows.Add(row);
            }
        }

        var top = rows.Where(r => r.Level == 1).ToList();
        var total = new TrialBalanceRow(
            string.Empty, string.Empty, 0, false,
            top.Sum(r => r.OpeningDebit), top.Sum(r => r.OpeningCredit),
            top.Sum(r => r.PeriodDebit), top.Sum(r => r.PeriodCredit),
            top.Sum(r => r.ClosingDebit), top.Sum(r => r.ClosingCredit));
        return new TrialBalance(rows, total);
    }

    private static (decimal Debit, decimal Credit) Sides(
        IReadOnlyList<TrialBalanceSum> sums, Func<TrialBalanceSum, decimal> balance, bool split)
    {
        if (!split)
        {
            var net = sums.Sum(balance);
            return (Math.Max(0m, net), Math.Max(0m, -net));
        }

        // One balance per partner; entries without a partner net per account.
        var buckets = sums.GroupBy(s => s.PartnerId ?? s.AccountId).Select(g => g.Sum(balance)).ToList();
        return (buckets.Where(b => b > 0m).Sum(), -buckets.Where(b => b < 0m).Sum());
    }
}

public sealed class GetTrialBalanceHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<GetTrialBalanceQuery, Result<TrialBalance>>
{
    public async Task<Result<TrialBalance>> HandleAsync(GetTrialBalanceQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        if (query.From > query.To)
        {
            return new Error("trial_balance.period", "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.");
        }

        await using var db = dbFactory.Create();
        var accounts = await db.Accounts.AsNoTracking().ToListAsync(cancellationToken);
        // Opening balance entries belong to the opening column even when dated on the first day of the period.
        var groups = await db.LedgerEntries
            .Where(e => e.PostingDate <= query.To)
            .GroupBy(e => new { e.AccountId, e.PartnerId, e.Side, Before = e.IsOpening || e.PostingDate < query.From })
            .Select(g => new { g.Key.AccountId, g.Key.PartnerId, g.Key.Side, g.Key.Before, Amount = g.Sum(e => e.Amount) })
            .ToListAsync(cancellationToken);
        var sums = groups
            .GroupBy(g => (g.AccountId, g.PartnerId))
            .Select(g => new TrialBalanceSum(
                g.Key.AccountId,
                g.Key.PartnerId,
                g.Where(x => x.Before).Sum(x => x.Side == LedgerSide.Debit ? x.Amount : -x.Amount),
                g.Where(x => !x.Before && x.Side == LedgerSide.Debit).Sum(x => x.Amount),
                g.Where(x => !x.Before && x.Side == LedgerSide.Credit).Sum(x => x.Amount)))
            .ToList();
        return Result.Success(TrialBalanceBuilder.Build(accounts, sums, query.TwoSided));
    }
}

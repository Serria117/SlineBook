using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Partners;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Reports;

/// <summary>Which debt a report is about: receivables (131) or payables (331), with all their detail accounts.</summary>
public enum DebtSide
{
    Receivable = 1,
    Payable = 2,
}

/// <summary>
/// Tuổi nợ at a date: what is still unsettled of each debt entry, by days since the invoice date, plus what is overdue:
/// the date is after the invoice's due date (hạn thanh toán) or, without one, after the invoice date plus the payment
/// term of the partner or, when it has none, of its group. With neither it is never overdue. Unsettled payments (advances, unused returns) are shown apart, so
/// <see cref="DebtAgingRow.Balance"/> equals the ledger balance.
/// </summary>
public sealed record GetDebtAgingQuery(DebtSide Side, DateOnly AsOf);

public sealed record DebtAgingRow(
    Guid PartnerId,
    string PartnerCode,
    string PartnerName,
    decimal UpTo30,
    decimal From31To60,
    decimal From61To90,
    decimal Over90,
    decimal Overdue,
    decimal Unapplied)
{
    public decimal OpenDebt => UpTo30 + From31To60 + From61To90 + Over90;

    public decimal Balance => OpenDebt - Unapplied;
}

/// <summary>
/// Đối chiếu công nợ: opening balance, increase, decrease and closing balance of each partner for a period.
/// Balances are positive when the debt is the normal way round (customer owes us, we owe the supplier).
/// </summary>
public sealed record GetDebtSummaryQuery(DebtSide Side, DateOnly From, DateOnly To);

public sealed record DebtSummaryRow(
    Guid PartnerId,
    string PartnerCode,
    string PartnerName,
    decimal Opening,
    decimal Increase,
    decimal Decrease)
{
    public decimal Closing => Opening + Increase - Decrease;
}

internal static class DebtData
{
    public sealed record Entry(Guid Id, Guid VoucherId, Guid PartnerId, DateOnly PostingDate, DateOnly? RefDate, DateOnly? InvoiceDate, bool IsOpening, bool IsIncrease, decimal Amount, DateOnly? DueDate);

    /// <summary>
    /// What is unsettled of one entry at a date. <see cref="Age"/> counts days since the invoice date; only a debt
    /// (<see cref="IsIncrease"/>) can be overdue, an unsettled payment never is.
    /// </summary>
    public sealed record OpenItem(Guid PartnerId, bool IsIncrease, decimal Open, int Age, bool IsOverdue);

    /// <summary>Ledger entries with a partner on the debt accounts, up to a date.</summary>
    public static async Task<List<Entry>> LoadAsync(
        IDatasetDbContext db, DebtSide side, DateOnly upTo, CancellationToken cancellationToken, Guid? partnerId = null)
    {
        var prefix = side == DebtSide.Receivable ? "131" : "331";
        var increaseSide = side == DebtSide.Receivable ? LedgerSide.Debit : LedgerSide.Credit;
        var raw = await (
            from e in db.LedgerEntries.AsNoTracking()
            join a in db.Accounts.AsNoTracking() on e.AccountId equals a.Id
            join v in db.Vouchers.AsNoTracking() on e.VoucherId equals v.Id
            where a.Number.StartsWith(prefix) && e.PartnerId != null && e.PostingDate <= upTo
                && (partnerId == null || e.PartnerId == partnerId)
            select new { Entry = e, v.InvoiceDate, v.DueDate })
            .ToListAsync(cancellationToken);
        return raw
            .Select(x => new Entry(x.Entry.Id, x.Entry.VoucherId, x.Entry.PartnerId!.Value, x.Entry.PostingDate, x.Entry.RefDate, x.InvoiceDate,
                x.Entry.IsOpening, x.Entry.Side == increaseSide, x.Entry.Amount, x.DueDate))
            .ToList();
    }

    /// <summary>
    /// The unsettled entries at a date, for all partners or one of them. The aging report and the posting warning share
    /// it, so both call the same debt overdue.
    /// </summary>
    public static async Task<List<OpenItem>> OpenItemsAsync(
        IDatasetDbContext db, DebtSide side, DateOnly asOf, Guid? partnerId, CancellationToken cancellationToken)
    {
        var entries = await LoadAsync(db, side, asOf, cancellationToken, partnerId);

        // Only settlements whose two sides both exist at the date count.
        var known = entries.Select(e => e.Id).ToHashSet();
        var query = db.Settlements.AsNoTracking().Where(x => x.SettledOn <= asOf);
        if (partnerId is not null)
        {
            var ids = known.ToList();
            query = query.Where(x => ids.Contains(x.IncreaseEntryId));
        }

        var settlements = (await query
                .Select(x => new { x.IncreaseEntryId, x.DecreaseEntryId, x.Amount })
                .ToListAsync(cancellationToken))
            .Where(x => known.Contains(x.IncreaseEntryId) && known.Contains(x.DecreaseEntryId))
            .ToList();
        var settled = settlements.Select(x => (Id: x.IncreaseEntryId, x.Amount))
            .Concat(settlements.Select(x => (Id: x.DecreaseEntryId, x.Amount)))
            .GroupBy(x => x.Id)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        var role = side == DebtSide.Receivable ? PartnerRoleType.Customer : PartnerRoleType.Supplier;
        var terms = await TermsAsync(db, role, partnerId, cancellationToken);

        var items = new List<OpenItem>();
        foreach (var entry in entries)
        {
            var open = entry.Amount - settled.GetValueOrDefault(entry.Id);
            if (open == 0m)
            {
                continue;
            }

            // An opening balance keeps the date of the invoice it came from.
            var date = (entry.IsOpening ? entry.RefDate : entry.InvoiceDate) ?? entry.PostingDate;
            var age = asOf.DayNumber - date.DayNumber;
            var overdue = entry.IsIncrease
                && (entry.DueDate is { } due ? asOf > due : terms.TryGetValue(entry.PartnerId, out var days) && age > days);
            items.Add(new OpenItem(entry.PartnerId, entry.IsIncrease, open, age, overdue));
        }

        return items;
    }

    /// <summary>Payment term in days by partner: its own, else the default of its group (as on the partner list).</summary>
    public static async Task<Dictionary<Guid, int>> TermsAsync(
        IDatasetDbContext db, PartnerRoleType role, Guid? partnerId, CancellationToken cancellationToken) =>
        await (
            from r in db.PartnerRoles.AsNoTracking()
            join g in db.PartnerGroups.AsNoTracking() on r.GroupId equals g.Id into groups
            from g in groups.DefaultIfEmpty()
            where r.Role == role && (partnerId == null || r.PartnerId == partnerId)
            select new { r.PartnerId, Days = r.PaymentTermDays ?? (g == null ? null : g.DefaultPaymentTermDays) })
            .Where(x => x.Days != null)
            .ToDictionaryAsync(x => x.PartnerId, x => x.Days!.Value, cancellationToken);

    public static async Task<Dictionary<Guid, (string Code, string Name)>> PartnersAsync(IDatasetDbContext db, IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        var partners = await db.Partners.AsNoTracking()
            .Where(p => wanted.Contains(p.Id))
            .Select(p => new { p.Id, p.Code, p.Name })
            .ToListAsync(cancellationToken);
        return partners.ToDictionary(p => p.Id, p => (p.Code, p.Name));
    }
}

public sealed class GetDebtAgingHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<GetDebtAgingQuery, Result<IReadOnlyList<DebtAgingRow>>>
{
    public async Task<Result<IReadOnlyList<DebtAgingRow>>> HandleAsync(GetDebtAgingQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var items = await DebtData.OpenItemsAsync(db, query.Side, query.AsOf, null, cancellationToken);
        var partners = await DebtData.PartnersAsync(db, items.Select(i => i.PartnerId), cancellationToken);

        var rows = new List<DebtAgingRow>();
        foreach (var group in items.GroupBy(i => i.PartnerId))
        {
            decimal b30 = 0, b60 = 0, b90 = 0, older = 0, overdue = 0, unapplied = 0;
            foreach (var item in group)
            {
                if (!item.IsIncrease)
                {
                    unapplied += item.Open;
                    continue;
                }

                if (item.Age <= 30)
                {
                    b30 += item.Open;
                }
                else if (item.Age <= 60)
                {
                    b60 += item.Open;
                }
                else if (item.Age <= 90)
                {
                    b90 += item.Open;
                }
                else
                {
                    older += item.Open;
                }

                if (item.IsOverdue)
                {
                    overdue += item.Open;
                }
            }

            if (b30 + b60 + b90 + older != 0m || unapplied != 0m)
            {
                var (code, name) = partners[group.Key];
                rows.Add(new DebtAgingRow(group.Key, code, name, b30, b60, b90, older, overdue, unapplied));
            }
        }

        return Result.Success<IReadOnlyList<DebtAgingRow>>(rows.OrderBy(r => r.PartnerCode, StringComparer.Ordinal).ToList());
    }
}

public sealed class GetDebtSummaryHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<GetDebtSummaryQuery, Result<IReadOnlyList<DebtSummaryRow>>>
{
    public async Task<Result<IReadOnlyList<DebtSummaryRow>>> HandleAsync(GetDebtSummaryQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var entries = await DebtData.LoadAsync(db, query.Side, query.To, cancellationToken);
        var partners = await DebtData.PartnersAsync(db, entries.Select(e => e.PartnerId), cancellationToken);

        var rows = new List<DebtSummaryRow>();
        foreach (var group in entries.GroupBy(e => e.PartnerId))
        {
            // Opening balances count as opening even though they are dated on the start day of the books.
            var opening = group.Where(e => e.IsOpening || e.PostingDate < query.From).Sum(e => e.IsIncrease ? e.Amount : -e.Amount);
            var within = group.Where(e => !e.IsOpening && e.PostingDate >= query.From).ToList();
            var increase = within.Where(e => e.IsIncrease).Sum(e => e.Amount);
            var decrease = within.Where(e => !e.IsIncrease).Sum(e => e.Amount);
            if (opening != 0m || increase != 0m || decrease != 0m)
            {
                var (code, name) = partners[group.Key];
                rows.Add(new DebtSummaryRow(group.Key, code, name, opening, increase, decrease));
            }
        }

        return Result.Success<IReadOnlyList<DebtSummaryRow>>(rows.OrderBy(r => r.PartnerCode, StringComparer.Ordinal).ToList());
    }
}

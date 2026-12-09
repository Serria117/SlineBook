using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Common;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Ledger;

public sealed record LedgerRowDto(
    DateOnly PostingDate,
    Guid VoucherId,
    string VoucherNumber,
    string? Description,
    string? CounterAccountNumber,
    string? PartnerName,
    decimal Debit,
    decimal Credit,
    decimal Balance);

/// <summary>
/// Detail ledger of one account ("sổ chi tiết"): opening balance, the entries of the period with a running balance,
/// and the closing balance. Balances are debit minus credit, so a credit balance is negative. Serves the cash book
/// (111), the bank book (112, one bank account) and the partner debt ledgers (131, 331…).
/// </summary>
public sealed record AccountLedger(
    Guid AccountId,
    string AccountNumber,
    string AccountName,
    decimal OpeningBalance,
    IReadOnlyList<LedgerRowDto> Rows,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal ClosingBalance);

public sealed record GetAccountLedgerQuery(Guid AccountId, DateOnly From, DateOnly To, Guid? PartnerId = null, Guid? BankAccountId = null);

public sealed class GetAccountLedgerHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<GetAccountLedgerQuery, Result<AccountLedger>>
{
    public async Task<Result<AccountLedger>> HandleAsync(GetAccountLedgerQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        if (query.To < query.From)
        {
            return new Error("ledger.range_invalid", "Đến ngày phải sau hoặc bằng từ ngày.");
        }

        await using var db = dbFactory.Create();
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == query.AccountId, cancellationToken);
        if (account is null)
        {
            return new Error("ledger.account_not_found", "Không tìm thấy tài khoản.");
        }

        // A parent account's ledger includes its detail accounts (by number prefix, ADR-041).
        var accountIds = (await db.Accounts.AsNoTracking().Where(a => a.Number.StartsWith(account.Number)).Select(a => new { a.Id, a.Number }).ToListAsync(cancellationToken))
            .Where(a => a.Id == account.Id || Domain.Accounts.Account.IsValidChildNumber(account.Number, a.Number))
            .Select(a => a.Id)
            .ToList();

        var entries = db.LedgerEntries.AsNoTracking().Where(e => accountIds.Contains(e.AccountId) && e.PostingDate <= query.To);
        if (query.PartnerId is { } partnerId)
        {
            entries = entries.Where(e => e.PartnerId == partnerId);
        }

        if (query.BankAccountId is { } bankId)
        {
            entries = entries.Where(e => e.BankAccountId == bankId);
        }

        var all = await entries.OrderBy(e => e.PostingDate).ThenBy(e => e.Seq).ToListAsync(cancellationToken);
        var before = all.Where(e => e.IsOpening || e.PostingDate < query.From).ToList();
        var opening = before.Where(e => e.Side == LedgerSide.Debit).Sum(e => e.Amount) - before.Where(e => e.Side == LedgerSide.Credit).Sum(e => e.Amount);
        var period = all.Where(e => !e.IsOpening && e.PostingDate >= query.From).ToList();

        var voucherIds = period.Select(e => e.VoucherId).Distinct().ToList();
        var vouchers = await db.Vouchers.AsNoTracking().Where(v => voucherIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, cancellationToken);
        var counterIds = period.Where(e => e.CounterAccountId != null).Select(e => e.CounterAccountId!.Value).Distinct().ToList();
        var counters = await db.Accounts.AsNoTracking().Where(a => counterIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Number, cancellationToken);
        var partnerIds = period.Where(e => e.PartnerId != null).Select(e => e.PartnerId!.Value).Distinct().ToList();
        var partners = await db.Partners.AsNoTracking().Where(p => partnerIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);

        var balance = opening;
        var rows = new List<LedgerRowDto>();
        foreach (var e in period)
        {
            var debit = e.Side == LedgerSide.Debit ? e.Amount : 0m;
            var credit = e.Side == LedgerSide.Credit ? e.Amount : 0m;
            balance += debit - credit;
            vouchers.TryGetValue(e.VoucherId, out var voucher);
            rows.Add(new LedgerRowDto(
                e.PostingDate, e.VoucherId, voucher?.Number ?? string.Empty, voucher?.Description,
                e.CounterAccountId is { } cid && counters.TryGetValue(cid, out var counter) ? counter : null,
                e.PartnerId is { } pid && partners.TryGetValue(pid, out var name) ? name : null,
                debit, credit, balance));
        }

        return Result.Success(new AccountLedger(account.Id, account.Number, account.Name, opening, rows, rows.Sum(r => r.Debit), rows.Sum(r => r.Credit), balance));
    }
}

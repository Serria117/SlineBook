using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Common;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Settlements;

public static class SettlementTexts
{
    public const string AccountNotFound = "Không tìm thấy tài khoản công nợ.";
    public const string NotDebtAccount = "Tài khoản {0} không theo dõi công nợ theo đối tượng.";
    public const string NothingToSettle = "Chưa chọn khoản nào để gạch.";
    public const string EntryNotFound = "Không tìm thấy dòng sổ cái cần gạch.";
    public const string WrongPartnerOrAccount = "Chỉ gạch được các dòng cùng đối tượng và cùng tài khoản.";
    public const string WrongSide = "Phải gạch dòng phát sinh nợ với dòng thanh toán (khác bên).";
    public const string OverSettled = "Số tiền gạch vượt số còn lại của dòng {0:N0}.";
    public const string NotFound = "Không tìm thấy lần gạch nợ.";
    public const string Locked = "Kỳ đã khóa sổ đến {0:dd/MM/yyyy}, không gạch hoặc bỏ gạch nợ được.";
}

public sealed record DebtEntryDto(
    Guid EntryId,
    Guid VoucherId,
    string VoucherNumber,
    DateOnly PostingDate,
    string? RefNumber,
    DateOnly? RefDate,
    decimal Amount,
    decimal Remaining,
    int Seq,
    bool IsOpening);

/// <summary>Debts (increases) and payments or advances (decreases) of one partner on one debt account, with what is left.</summary>
public sealed record OpenDebts(
    Guid AccountId,
    string AccountNumber,
    string AccountName,
    IReadOnlyList<DebtEntryDto> Increases,
    IReadOnlyList<DebtEntryDto> Decreases);

public sealed record GetOpenDebtsQuery(Guid PartnerId, Guid AccountId, bool IncludeSettled = false);

public sealed class GetOpenDebtsHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<GetOpenDebtsQuery, Result<OpenDebts>>
{
    public async Task<Result<OpenDebts>> HandleAsync(GetOpenDebtsQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == query.AccountId, cancellationToken);
        if (account is null)
        {
            return new Error("settlement.account_not_found", SettlementTexts.AccountNotFound);
        }

        var entries = await db.LedgerEntries.AsNoTracking()
            .Where(e => e.PartnerId == query.PartnerId && e.AccountId == query.AccountId)
            .OrderBy(e => e.PostingDate).ThenBy(e => e.Seq)
            .ToListAsync(cancellationToken);
        var ids = entries.Select(e => e.Id).ToList();
        var settled = new Dictionary<Guid, decimal>();
        foreach (var s in await db.Settlements.AsNoTracking().Where(s => ids.Contains(s.IncreaseEntryId) || ids.Contains(s.DecreaseEntryId)).ToListAsync(cancellationToken))
        {
            settled[s.IncreaseEntryId] = settled.GetValueOrDefault(s.IncreaseEntryId) + s.Amount;
            settled[s.DecreaseEntryId] = settled.GetValueOrDefault(s.DecreaseEntryId) + s.Amount;
        }

        var voucherIds = entries.Select(e => e.VoucherId).Distinct().ToList();
        var numbers = await db.Vouchers.AsNoTracking().Where(v => voucherIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Number, cancellationToken);
        var increaseSide = IncreaseSide(account);

        DebtEntryDto ToDto(LedgerEntry e) => new(
            e.Id, e.VoucherId, numbers.GetValueOrDefault(e.VoucherId, string.Empty), e.PostingDate, e.RefNumber, e.RefDate,
            e.Amount, e.Amount - settled.GetValueOrDefault(e.Id), e.Seq, e.IsOpening);

        bool Keep(DebtEntryDto d) => query.IncludeSettled || d.Remaining > 0m;
        var increases = entries.Where(e => e.Side == increaseSide).Select(ToDto).Where(Keep).ToList();
        var decreases = entries.Where(e => e.Side != increaseSide).Select(ToDto).Where(Keep).ToList();
        return Result.Success(new OpenDebts(account.Id, account.Number, account.Name, increases, decreases));
    }

    /// <summary>The side that creates debt: debit for receivables, advances and other receivables (131, 141, 138); credit for the payables (331, 334, 338).</summary>
    public static LedgerSide IncreaseSide(Account account) =>
        ReceivablePrefixes.Any(p => account.Number.StartsWith(p, StringComparison.Ordinal)) ? LedgerSide.Debit : LedgerSide.Credit;

    // The charts mark 131 and 331 as two-sided accounts, so the side comes from the account family instead.
    private static readonly string[] ReceivablePrefixes = ["131", "141", "138"];
}

public sealed record SettleCommand(Guid PartnerId, Guid AccountId, IReadOnlyList<SettleAllocation> Allocations, DateOnly SettledOn, SettlementKind Kind = SettlementKind.Manual);

public sealed class SettleHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<SettleCommand, Result<int>>
{
    public async Task<Result<int>> HandleAsync(SettleCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.SettlementManage) is { } forbidden)
        {
            return forbidden;
        }

        if (command.Allocations.Count == 0)
        {
            return new Error("settlement.empty", SettlementTexts.NothingToSettle);
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == command.AccountId, cancellationToken);
            if (account is null)
            {
                return new Error("settlement.account_not_found", SettlementTexts.AccountNotFound);
            }

            if (!Vouchers.VoucherPostingChecker.IsDebtAccount(account.Number))
            {
                return new Error("settlement.not_debt_account", string.Format(CultureInfo.CurrentCulture, SettlementTexts.NotDebtAccount, account.Number));
            }

            var lockDate = (await db.PeriodLock.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.LockDate;
            if (lockDate is { } locked && command.SettledOn <= locked)
            {
                return new Error("settlement.period_locked", string.Format(CultureInfo.CurrentCulture, SettlementTexts.Locked, locked));
            }

            var entryIds = command.Allocations.SelectMany(a => new[] { a.IncreaseEntryId, a.DecreaseEntryId }).Distinct().ToList();
            var entries = await db.LedgerEntries.AsNoTracking().Where(e => entryIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, cancellationToken);
            var used = new Dictionary<Guid, decimal>();
            foreach (var s in await db.Settlements.AsNoTracking().Where(s => entryIds.Contains(s.IncreaseEntryId) || entryIds.Contains(s.DecreaseEntryId)).ToListAsync(cancellationToken))
            {
                used[s.IncreaseEntryId] = used.GetValueOrDefault(s.IncreaseEntryId) + s.Amount;
                used[s.DecreaseEntryId] = used.GetValueOrDefault(s.DecreaseEntryId) + s.Amount;
            }

            var increaseSide = GetOpenDebtsHandler.IncreaseSide(account);
            var created = new List<Settlement>();
            foreach (var allocation in command.Allocations)
            {
                if (!entries.TryGetValue(allocation.IncreaseEntryId, out var increase) || !entries.TryGetValue(allocation.DecreaseEntryId, out var decrease))
                {
                    return new Error("settlement.entry_not_found", SettlementTexts.EntryNotFound);
                }

                if (increase.PartnerId != command.PartnerId || decrease.PartnerId != command.PartnerId
                    || increase.AccountId != command.AccountId || decrease.AccountId != command.AccountId)
                {
                    return new Error("settlement.wrong_partner_or_account", SettlementTexts.WrongPartnerOrAccount);
                }

                if (increase.Side != increaseSide || decrease.Side == increaseSide)
                {
                    return new Error("settlement.wrong_side", SettlementTexts.WrongSide);
                }

                foreach (var entry in new[] { increase, decrease })
                {
                    used[entry.Id] = used.GetValueOrDefault(entry.Id) + allocation.Amount;
                    if (used[entry.Id] > entry.Amount)
                    {
                        return new Error("settlement.over_settled", string.Format(CultureInfo.CurrentCulture, SettlementTexts.OverSettled, entry.Amount - (used[entry.Id] - allocation.Amount)));
                    }
                }

                created.Add(Settlement.Create(command.PartnerId, command.AccountId, increase.Id, decrease.Id, allocation.Amount, command.SettledOn, command.Kind));
            }

            db.Settlements.AddRange(created);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success(created.Count);
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }
    }
}

public sealed record SettlementDto(
    Guid Id,
    DateOnly SettledOn,
    SettlementKind Kind,
    decimal Amount,
    string IncreaseVoucherNumber,
    string? IncreaseRefNumber,
    string DecreaseVoucherNumber);

public sealed record ListSettlementsQuery(Guid PartnerId, Guid AccountId);

public sealed class ListSettlementsHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<ListSettlementsQuery, Result<IReadOnlyList<SettlementDto>>>
{
    public async Task<Result<IReadOnlyList<SettlementDto>>> HandleAsync(ListSettlementsQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var settlements = await db.Settlements.AsNoTracking()
            .Where(s => s.PartnerId == query.PartnerId && s.AccountId == query.AccountId)
            .OrderByDescending(s => s.SettledOn)
            .ToListAsync(cancellationToken);
        var entryIds = settlements.SelectMany(s => new[] { s.IncreaseEntryId, s.DecreaseEntryId }).Distinct().ToList();
        var entries = await db.LedgerEntries.AsNoTracking().Where(e => entryIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, cancellationToken);
        var voucherIds = entries.Values.Select(e => e.VoucherId).Distinct().ToList();
        var numbers = await db.Vouchers.AsNoTracking().Where(v => voucherIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Number, cancellationToken);

        string Number(Guid entryId) => numbers.GetValueOrDefault(entries[entryId].VoucherId, string.Empty);
        IReadOnlyList<SettlementDto> items = settlements
            .Select(s => new SettlementDto(s.Id, s.SettledOn, s.Kind, s.Amount, Number(s.IncreaseEntryId), entries[s.IncreaseEntryId].RefNumber, Number(s.DecreaseEntryId)))
            .ToList();
        return Result.Success(items);
    }
}

public sealed record UnsettleCommand(Guid SettlementId);

public sealed class UnsettleHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<UnsettleCommand, Result>
{
    public async Task<Result> HandleAsync(UnsettleCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.SettlementManage) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        var settlement = await db.Settlements.SingleOrDefaultAsync(s => s.Id == command.SettlementId, cancellationToken);
        if (settlement is null)
        {
            return Result.Failure(new Error("settlement.not_found", SettlementTexts.NotFound));
        }

        var lockDate = (await db.PeriodLock.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.LockDate;
        if (lockDate is { } locked && settlement.SettledOn <= locked)
        {
            return Result.Failure(new Error("settlement.period_locked", string.Format(CultureInfo.CurrentCulture, SettlementTexts.Locked, locked)));
        }

        db.Settlements.Remove(settlement);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

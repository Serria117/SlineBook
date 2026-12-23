using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Catalogs;
using SlineBook.Domain.Common;
using SlineBook.Domain.Inventory;
using SlineBook.Domain.Policies;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Inventory;

public sealed record OpeningStockDto(
    Guid Id, Guid ItemId, string ItemCode, string ItemName, string? UnitName, Guid WarehouseId, string WarehouseName,
    decimal Quantity, decimal Amount, uint RowVersion);

/// <summary>Opening stock rows, with their total next to the opening balance of the inventory accounts (152, 153, 155, 156).</summary>
public sealed record OpeningStockList(IReadOnlyList<OpeningStockDto> Rows, decimal StockTotal, decimal AccountTotal);

public sealed record ListOpeningStockQuery;

public sealed class ListOpeningStockHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<ListOpeningStockQuery, Result<OpeningStockList>>
{
    public async Task<Result<OpeningStockList>> HandleAsync(ListOpeningStockQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var stocks = await db.OpeningStocks.AsNoTracking().ToListAsync(cancellationToken);
        var names = await ItemNames.LoadAsync(db, stocks.Select(s => s.ItemId), cancellationToken);
        var warehouses = await StockPosting.WarehouseNamesAsync(db, cancellationToken);
        var rows = stocks
            .Select(s => new OpeningStockDto(
                s.Id, s.ItemId, names[s.ItemId].Code, names[s.ItemId].Name, names[s.ItemId].Unit,
                s.WarehouseId, warehouses.GetValueOrDefault(s.WarehouseId, "?"), s.Quantity, s.Amount, s.RowVersion))
            .OrderBy(r => r.WarehouseName).ThenBy(r => r.ItemCode)
            .ToList();

        var accountIds = (await db.Accounts.AsNoTracking().ToListAsync(cancellationToken))
            .Where(a => a.Number.StartsWith("152", StringComparison.Ordinal) || a.Number.StartsWith("153", StringComparison.Ordinal)
                || a.Number.StartsWith("155", StringComparison.Ordinal) || a.Number.StartsWith("156", StringComparison.Ordinal))
            .Select(a => a.Id)
            .ToList();
        var entries = await db.LedgerEntries.AsNoTracking()
            .Where(e => e.IsOpening && accountIds.Contains(e.AccountId))
            .Select(e => new { e.Side, e.Amount })
            .ToListAsync(cancellationToken);
        var accountTotal = entries.Sum(e => e.Side == LedgerSide.Debit ? e.Amount : -e.Amount);
        return Result.Success(new OpeningStockList(rows, rows.Sum(r => r.Amount), accountTotal));
    }
}

public sealed record SaveOpeningStockCommand(Guid? Id, Guid ItemId, Guid WarehouseId, decimal Quantity, decimal Amount, uint RowVersion = 0);

public sealed class SaveOpeningStockHandler(
    IDatasetDbContextFactory dbFactory, Authorizer authorizer, PostingAccountResolver resolver, IClock clock)
    : ICommandHandler<SaveOpeningStockCommand, Result>
{
    public async Task<Result> HandleAsync(SaveOpeningStockCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.OpeningManage) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await db.PeriodLock.AsNoTracking().Select(p => p.LockDate).FirstOrDefaultAsync(cancellationToken) is not null)
        {
            return Result.Failure(new Error("stock.opening_locked", StockTexts.OpeningLocked));
        }

        var item = await db.Items.AsNoTracking().SingleOrDefaultAsync(i => i.Id == command.ItemId, cancellationToken);
        if (item?.Kind == ItemKind.Service)
        {
            return Result.Failure(new Error("stock.opening_service", StockTexts.OpeningService));
        }

        if (await db.OpeningStocks.AnyAsync(s => s.ItemId == command.ItemId && s.WarehouseId == command.WarehouseId && s.Id != command.Id, cancellationToken))
        {
            return Result.Failure(new Error("stock.opening_exists", StockTexts.OpeningExists));
        }

        try
        {
            if (command.Id is { } id)
            {
                var existing = await db.OpeningStocks.SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
                if (existing is null || existing.ItemId != command.ItemId || existing.WarehouseId != command.WarehouseId)
                {
                    return Result.Failure(new Error("stock.opening_not_found", StockTexts.OpeningNotFound));
                }

                db.Entry(existing).Property(x => x.RowVersion).OriginalValue = command.RowVersion;
                existing.Update(command.Quantity, command.Amount);
            }
            else
            {
                db.OpeningStocks.Add(OpeningStock.Create(command.ItemId, command.WarehouseId, command.Quantity, command.Amount));
            }

            await db.SaveChangesAsync(cancellationToken);
            var repriced = await OpeningRepricing.RunAsync(db, resolver, command.ItemId, command.WarehouseId, clock.Today, cancellationToken);
            if (repriced.IsFailure)
            {
                return repriced;
            }

            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }
        catch (DomainException ex)
        {
            return Result.Failure(new Error(ex.Code, ex.Message));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(new Error("concurrency", AppMessages.ConcurrencyConflict));
        }
    }
}

public sealed record DeleteOpeningStockCommand(Guid Id);

public sealed class DeleteOpeningStockHandler(
    IDatasetDbContextFactory dbFactory, Authorizer authorizer, PostingAccountResolver resolver, IClock clock)
    : ICommandHandler<DeleteOpeningStockCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteOpeningStockCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.OpeningManage) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await db.PeriodLock.AsNoTracking().Select(p => p.LockDate).FirstOrDefaultAsync(cancellationToken) is not null)
        {
            return Result.Failure(new Error("stock.opening_locked", StockTexts.OpeningLocked));
        }

        var existing = await db.OpeningStocks.SingleOrDefaultAsync(s => s.Id == command.Id, cancellationToken);
        if (existing is null)
        {
            return Result.Failure(new Error("stock.opening_not_found", StockTexts.OpeningNotFound));
        }

        db.OpeningStocks.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        var repriced = await OpeningRepricing.RunAsync(db, resolver, existing.ItemId, existing.WarehouseId, clock.Today, cancellationToken);
        if (repriced.IsFailure)
        {
            return repriced;
        }

        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }
}

internal static class OpeningRepricing
{
    public static async Task<Result> RunAsync(
        IDatasetDbContext db, PostingAccountResolver resolver, Guid itemId, Guid warehouseId, DateOnly today, CancellationToken cancellationToken)
    {
        var first = await db.StockMovements.AsNoTracking()
            .Where(m => m.ItemId == itemId && m.WarehouseId == warehouseId)
            .OrderBy(m => m.PostingDate)
            .Select(m => (DateOnly?)m.PostingDate)
            .FirstOrDefaultAsync(cancellationToken);
        return await StockPosting.RepriceAsync(db, resolver, [(itemId, warehouseId)], first ?? today, null, cancellationToken);
    }
}

/// <summary>"Tính giá xuất kho": period-end average of one month.</summary>
public sealed record CalculateStockCostCommand(int Year, int Month);

/// <summary>Number of issues priced.</summary>
public sealed record StockCostResult(int Issues);

public sealed class CalculateStockCostHandler(
    IDatasetDbContextFactory dbFactory, Authorizer authorizer, PostingAccountResolver resolver)
    : ICommandHandler<CalculateStockCostCommand, Result<StockCostResult>>
{
    public async Task<Result<StockCostResult>> HandleAsync(CalculateStockCostCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherPost) is { } forbidden)
        {
            return forbidden;
        }

        var start = new DateOnly(command.Year, command.Month, 1);
        var end = start.AddMonths(1).AddDays(-1);
        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var policy = await StockPolicy.LoadAsync(db, end, cancellationToken);
        if (policy.Method != InventoryCostingMethod.PeriodAverage)
        {
            return new Error("stock.not_period_average", StockTexts.NotPeriodAverage);
        }

        var lockDate = await db.PeriodLock.AsNoTracking().Select(p => p.LockDate).FirstOrDefaultAsync(cancellationToken);
        if (lockDate is { } locked && locked >= start)
        {
            return new Error("stock.locked", StockTexts.LockedPeriod);
        }

        var earlier = await db.StockMovements.AsNoTracking()
            .Where(m => m.IsCostProvisional && m.PostingDate < start && (lockDate == null || m.PostingDate > lockDate))
            .OrderBy(m => m.PostingDate)
            .Select(m => (DateOnly?)m.PostingDate)
            .FirstOrDefaultAsync(cancellationToken);
        if (earlier is { } date)
        {
            return new Error("stock.earlier_month", string.Format(CultureInfo.GetCultureInfo("vi-VN"), StockTexts.EarlierMonthNotCalculated, date.Month, date.Year));
        }

        var movements = await db.StockMovements.Where(m => m.PostingDate <= end).ToListAsync(cancellationToken);
        var transferIssues = movements.Where(m => m.TransferMovementId != null).Select(m => m.TransferMovementId!.Value).ToHashSet();
        var openings = (await db.OpeningStocks.AsNoTracking().ToListAsync(cancellationToken))
            .ToDictionary(o => (o.ItemId, o.WarehouseId), o => (o.Quantity, o.Amount));
        var changed = new HashSet<Guid>();
        var issues = 0;
        // By item: warehouses linked by transfers are priced together.
        foreach (var item in movements.GroupBy(m => m.ItemId))
        {
            var warehouses = new Dictionary<Guid, PeriodStock>();
            foreach (var group in item.GroupBy(m => m.WarehouseId))
            {
                var (quantity, amount) = openings.GetValueOrDefault((item.Key, group.Key));
                var earlierMovements = group.Where(m => m.PostingDate < start).ToList();
                foreach (var m in earlierMovements)
                {
                    quantity += m.IsReceipt ? m.Quantity : -m.Quantity;
                    amount += m.IsReceipt ? m.Amount : -m.Amount;
                }

                warehouses[group.Key] = new PeriodStock(
                    quantity, amount,
                    StockPosting.Moves(group.Where(m => m.PostingDate >= start).ToList(), null, transferIssues).ToList(),
                    StockPosting.Moves(earlierMovements, null, transferIssues).ToList());
            }

            var costs = StockCosting.PeriodAverage(warehouses);
            foreach (var m in item.Where(m => m.PostingDate >= start && StockPosting.IsPriced(m)))
            {
                if (m.Amount != costs[m.Id])
                {
                    changed.Add(m.VoucherId);
                }

                m.SetCost(costs[m.Id], false);
                if (!m.IsReceipt && m.AllowanceQuantity is null)
                {
                    issues++;
                }
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        var rebuilt = await StockPosting.RebuildCostLinesAsync(db, resolver, changed, cancellationToken);
        if (rebuilt.IsFailure)
        {
            return rebuilt.Error!;
        }

        await transaction.CommitAsync(cancellationToken);
        return Result.Success(new StockCostResult(issues));
    }
}

public sealed record StockSummaryRow(
    Guid ItemId, string ItemCode, string ItemName, string? UnitName, Guid WarehouseId, string WarehouseName,
    decimal OpeningQuantity, decimal OpeningAmount, decimal ReceiptQuantity, decimal ReceiptAmount,
    decimal IssueQuantity, decimal IssueAmount, bool HasProvisionalCost)
{
    public decimal ClosingQuantity => OpeningQuantity + ReceiptQuantity - IssueQuantity;

    public decimal ClosingAmount => OpeningAmount + ReceiptAmount - IssueAmount;
}

/// <summary>"Tổng hợp nhập - xuất - tồn".</summary>
public sealed record StockSummaryQuery(DateOnly From, DateOnly To, Guid? WarehouseId = null);

public sealed class StockSummaryHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<StockSummaryQuery, Result<IReadOnlyList<StockSummaryRow>>>
{
    public async Task<Result<IReadOnlyList<StockSummaryRow>>> HandleAsync(StockSummaryQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var movements = await db.StockMovements.AsNoTracking()
            .Where(m => m.PostingDate <= query.To && (query.WarehouseId == null || m.WarehouseId == query.WarehouseId))
            .ToListAsync(cancellationToken);
        var openings = await db.OpeningStocks.AsNoTracking()
            .Where(o => query.WarehouseId == null || o.WarehouseId == query.WarehouseId)
            .ToListAsync(cancellationToken);
        var keys = movements.Select(m => (m.ItemId, m.WarehouseId)).Concat(openings.Select(o => (o.ItemId, o.WarehouseId))).Distinct().ToList();
        var names = await ItemNames.LoadAsync(db, keys.Select(k => k.ItemId), cancellationToken);
        var warehouses = await StockPosting.WarehouseNamesAsync(db, cancellationToken);
        var byKey = movements.ToLookup(m => (m.ItemId, m.WarehouseId));
        var rows = new List<StockSummaryRow>();
        foreach (var key in keys)
        {
            var opening = openings.FirstOrDefault(o => o.ItemId == key.ItemId && o.WarehouseId == key.WarehouseId);
            var before = byKey[key].Where(m => m.PostingDate < query.From).ToList();
            var period = byKey[key].Where(m => m.PostingDate >= query.From).ToList();
            rows.Add(new StockSummaryRow(
                key.ItemId, names[key.ItemId].Code, names[key.ItemId].Name, names[key.ItemId].Unit,
                key.WarehouseId, warehouses.GetValueOrDefault(key.WarehouseId, "?"),
                (opening?.Quantity ?? 0m) + before.Sum(m => m.IsReceipt ? m.Quantity : -m.Quantity),
                (opening?.Amount ?? 0m) + before.Sum(m => m.IsReceipt ? m.Amount : -m.Amount),
                period.Where(m => m.IsReceipt).Sum(m => m.Quantity), period.Where(m => m.IsReceipt).Sum(m => m.Amount),
                period.Where(m => !m.IsReceipt).Sum(m => m.Quantity), period.Where(m => !m.IsReceipt).Sum(m => m.Amount),
                period.Any(m => m.IsCostProvisional)));
        }

        return Result.Success<IReadOnlyList<StockSummaryRow>>(rows.OrderBy(r => r.WarehouseName).ThenBy(r => r.ItemCode).ToList());
    }
}

public sealed record StockCardRow(
    DateOnly Date, string VoucherNumber, string? Description,
    decimal ReceiptQuantity, decimal ReceiptAmount, decimal IssueQuantity, decimal IssueAmount,
    decimal BalanceQuantity, decimal BalanceAmount, bool IsCostProvisional);

public sealed record StockCard(decimal OpeningQuantity, decimal OpeningAmount, IReadOnlyList<StockCardRow> Rows);

/// <summary>"Thẻ kho" of one item in one warehouse.</summary>
public sealed record StockCardQuery(Guid ItemId, Guid WarehouseId, DateOnly From, DateOnly To);

public sealed class StockCardHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<StockCardQuery, Result<StockCard>>
{
    public async Task<Result<StockCard>> HandleAsync(StockCardQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var (quantity, amount) = await StockPosting.OpeningAsync(db, query.ItemId, query.WarehouseId, cancellationToken);
        var movements = await db.StockMovements.AsNoTracking()
            .Where(m => m.ItemId == query.ItemId && m.WarehouseId == query.WarehouseId && m.PostingDate <= query.To)
            .ToListAsync(cancellationToken);

        // The card lists movements in the order they are costed.
        var byId = movements.ToDictionary(m => m.Id);
        var transferIssues = await StockPosting.TransferIssuesAsync(db, query.ItemId, cancellationToken);
        movements = StockCosting.InOrder(StockPosting.Moves(movements, null, transferIssues)).Select(m => byId[m.Id]).ToList();
        var voucherIds = movements.Select(m => m.VoucherId).Distinct().ToList();
        var vouchers = await db.Vouchers.AsNoTracking().Where(v => voucherIds.Contains(v.Id))
            .Select(v => new { v.Id, v.Number, v.Description })
            .ToDictionaryAsync(v => v.Id, cancellationToken);
        var rows = new List<StockCardRow>();
        decimal openingQuantity = quantity, openingAmount = amount;
        foreach (var m in movements)
        {
            quantity += m.IsReceipt ? m.Quantity : -m.Quantity;
            amount += m.IsReceipt ? m.Amount : -m.Amount;
            if (m.PostingDate < query.From)
            {
                openingQuantity = quantity;
                openingAmount = amount;
                continue;
            }

            rows.Add(new StockCardRow(
                m.PostingDate, vouchers[m.VoucherId].Number, vouchers[m.VoucherId].Description,
                m.IsReceipt ? m.Quantity : 0m, m.IsReceipt ? m.Amount : 0m, m.IsReceipt ? 0m : m.Quantity, m.IsReceipt ? 0m : m.Amount,
                quantity, amount, m.IsCostProvisional));
        }

        return Result.Success(new StockCard(openingQuantity, openingAmount, rows));
    }
}

/// <summary>Whether issuing more than is in stock only warns instead of blocking.</summary>
public sealed record GetStockSettingsQuery;

public sealed record StockSettingsDto(bool AllowNegativeStock);

public sealed class GetStockSettingsHandler(IDatasetDbContextFactory dbFactory)
    : IQueryHandler<GetStockSettingsQuery, Result<StockSettingsDto>>
{
    public async Task<Result<StockSettingsDto>> HandleAsync(GetStockSettingsQuery query, CancellationToken cancellationToken = default)
    {
        await using var db = dbFactory.Create();
        var allow = await db.BusinessProfile.AsNoTracking().Select(p => p.AllowNegativeStock).FirstOrDefaultAsync(cancellationToken);
        return Result.Success(new StockSettingsDto(allow));
    }
}

public sealed record SetStockSettingsCommand(bool AllowNegativeStock);

public sealed class SetStockSettingsHandler(
    IDatasetDbContextFactory dbFactory, Authorizer authorizer, ICurrentSession session, IClock clock)
    : ICommandHandler<SetStockSettingsCommand, Result>
{
    public async Task<Result> HandleAsync(SetStockSettingsCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PolicyChange) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        var profile = await db.BusinessProfile.SingleOrDefaultAsync(cancellationToken);
        if (profile is null)
        {
            profile = BusinessProfile.Create(BusinessSector.Trade);
            db.BusinessProfile.Add(profile);
        }

        profile.SetAllowNegativeStock(command.AllowNegativeStock);
        profile.UpdatedAt = clock.Now;
        profile.UpdatedBy = session.User?.UserName;
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

internal static class ItemNames
{
    public static async Task<Dictionary<Guid, (string Code, string Name, string? Unit)>> LoadAsync(
        IDatasetDbContext db, IEnumerable<Guid> itemIds, CancellationToken cancellationToken)
    {
        var ids = itemIds.Distinct().ToList();
        var items = await db.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).ToListAsync(cancellationToken);
        var unitIds = items.Where(i => i.UnitId != null).Select(i => i.UnitId!.Value).Distinct().ToList();
        var units = await db.CatalogItems.AsNoTracking().Where(u => unitIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, cancellationToken);
        return items.ToDictionary(i => i.Id, i => (i.Code, i.Name, i.UnitId is { } u ? units.GetValueOrDefault(u) : null));
    }
}

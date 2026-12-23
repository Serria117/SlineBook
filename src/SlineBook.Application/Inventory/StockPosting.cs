using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Catalogs;
using SlineBook.Domain.Inventory;
using SlineBook.Domain.Policies;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Application.Inventory;

/// <summary>Stock settings in force on a date.</summary>
public sealed record StockPolicy(InventorySystem System, InventoryCostingMethod Method, bool AllowNegative)
{
    public static async Task<StockPolicy> LoadAsync(IDatasetDbContext db, DateOnly date, CancellationToken cancellationToken)
    {
        var policies = await db.AccountingPolicies.AsNoTracking()
            .Where(p => p.Kind == PolicyKind.InventorySystem || p.Kind == PolicyKind.InventoryCosting)
            .ToListAsync(cancellationToken);
        var system = Enum.TryParse<InventorySystem>(PolicyRules.ValueOn(policies, PolicyKind.InventorySystem, date), out var s) ? s : InventorySystem.Perpetual;
        var method = Enum.TryParse<InventoryCostingMethod>(PolicyRules.ValueOn(policies, PolicyKind.InventoryCosting, date), out var m) ? m : InventoryCostingMethod.PeriodAverage;
        var allow = await db.BusinessProfile.AsNoTracking().Select(p => p.AllowNegativeStock).FirstOrDefaultAsync(cancellationToken);
        return new StockPolicy(system, method, allow);
    }
}

public sealed record StockCheck(IReadOnlyList<VoucherIssue> Errors, IReadOnlyList<VoucherIssue> Warnings)
{
    public static StockCheck Empty { get; } = new([], []);
}

/// <summary>Cost of one sold line: debit cost of goods sold, credit the inventory account.</summary>
public sealed record CostEstimate(Guid CostAccountId, Guid InventoryAccountId, decimal Amount);

/// <summary>
/// The stock side of posting a purchase or sales voucher: lines with a warehouse write receipts or issues, issues are
/// priced, and the cost of goods sold is booked as Cost lines on the sales voucher.
/// </summary>
public static class StockPosting
{
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    private static List<VoucherLine> StockLines(Voucher voucher) =>
        voucher.Type is VoucherType.PurchaseInvoice or VoucherType.SalesInvoice
            ? voucher.Lines.Where(l => l.Kind == VoucherLineKind.Main && l.WarehouseId != null).OrderBy(l => l.LineNo).ToList()
            : [];

    /// <summary>Checks before posting. Too little stock is an error, or a warning when the dataset allows it.</summary>
    public static async Task<StockCheck> CheckAsync(IDatasetDbContext db, PostingAccountResolver resolver, Voucher voucher, CancellationToken cancellationToken)
    {
        var lines = StockLines(voucher);
        if (lines.Count == 0)
        {
            return StockCheck.Empty;
        }

        var errors = new List<VoucherIssue>();
        var warnings = new List<VoucherIssue>();
        var policy = await StockPolicy.LoadAsync(db, voucher.PostingDate, cancellationToken);
        if (policy.System == InventorySystem.Periodic)
        {
            errors.Add(new VoucherIssue("stock.periodic", StockTexts.PeriodicNotSupported));
        }
        else if (policy.Method is InventoryCostingMethod.Fifo or InventoryCostingMethod.SpecificIdentification)
        {
            errors.Add(new VoucherIssue("stock.method", StockTexts.MethodNotSupported));
        }

        var itemIds = lines.Where(l => l.ItemId != null).Select(l => l.ItemId!.Value).Distinct().ToList();
        var items = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, cancellationToken);
        var warehouses = await WarehouseNamesAsync(db, cancellationToken);
        foreach (var line in lines)
        {
            if (line.ItemId is not { } itemId || !items.TryGetValue(itemId, out var item) || line.Quantity is not > 0m)
            {
                errors.Add(new VoucherIssue("stock.line_incomplete", string.Format(Vietnamese, StockTexts.LineNeedsItemAndQuantity, line.LineNo)));
            }
            else if (item.Kind == ItemKind.Service)
            {
                errors.Add(new VoucherIssue("stock.service", string.Format(Vietnamese, StockTexts.ServiceNotStocked, line.LineNo, item.Code)));
            }
            else if (!warehouses.ContainsKey(line.WarehouseId!.Value))
            {
                errors.Add(new VoucherIssue("stock.warehouse", string.Format(Vietnamese, StockTexts.WarehouseMissing, line.LineNo)));
            }
        }

        if (errors.Count > 0 || voucher.Type != VoucherType.SalesInvoice)
        {
            return new StockCheck(errors, warnings);
        }

        var roles = await resolver.ResolveAsync(db, voucher.PostingDate, [PostingRole.CostOfGoodsSold], cancellationToken);
        if (roles.IsFailure)
        {
            errors.Add(new VoucherIssue(roles.Error!.Code, roles.Error.Message));
        }

        foreach (var group in lines.GroupBy(l => (Item: l.ItemId!.Value, Warehouse: l.WarehouseId!.Value)))
        {
            var (openingQuantity, _) = await OpeningAsync(db, group.Key.Item, group.Key.Warehouse, cancellationToken);
            var moves = await MovesAsync(db, group.Key.Item, group.Key.Warehouse, cancellationToken);
            var issue = group.Sum(l => l.Quantity!.Value);
            moves.Add(new CostingMove(Guid.NewGuid(), voucher.PostingDate, false, issue, 0m, long.MaxValue));
            var lowest = StockCosting.LowestQuantity(openingQuantity, moves, voucher.PostingDate);
            if (lowest < 0m)
            {
                var message = string.Format(Vietnamese, StockTexts.NotEnoughStock, items[group.Key.Item].Code, warehouses[group.Key.Warehouse], -lowest);
                (policy.AllowNegative ? warnings : errors).Add(new VoucherIssue("stock.negative", message));
            }
        }

        return new StockCheck(errors, warnings);
    }

    /// <summary>
    /// The cost of goods a draft sale would book if posted now, one row per stock line; nothing is written. Call it only
    /// when <see cref="CheckAsync"/> found no error.
    /// </summary>
    public static async Task<Result<IReadOnlyList<CostEstimate>>> EstimateCostAsync(
        IDatasetDbContext db, PostingAccountResolver resolver, Voucher voucher, CancellationToken cancellationToken)
    {
        var lines = StockLines(voucher);
        if (lines.Count == 0 || voucher.Type != VoucherType.SalesInvoice)
        {
            return Result.Success<IReadOnlyList<CostEstimate>>([]);
        }

        var roles = await resolver.ResolveAsync(db, voucher.PostingDate, [PostingRole.CostOfGoodsSold], cancellationToken);
        if (roles.IsFailure)
        {
            return roles.Error!;
        }

        var lockDate = (await db.PeriodLock.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.LockDate;
        var estimates = new List<(int LineNo, CostEstimate Cost)>();
        foreach (var group in lines.GroupBy(l => (Item: l.ItemId!.Value, Warehouse: l.WarehouseId!.Value)))
        {
            var account = await InventoryAccountAsync(db, resolver, group.Key.Item, group.Key.Warehouse, voucher.PostingDate, cancellationToken);
            if (account.IsFailure)
            {
                return account.Error!;
            }

            var (openingQuantity, openingAmount) = await OpeningAsync(db, group.Key.Item, group.Key.Warehouse, cancellationToken);
            var movements = await db.StockMovements.AsNoTracking()
                .Where(m => m.ItemId == group.Key.Item && m.WarehouseId == group.Key.Warehouse).ToListAsync(cancellationToken);

            // The new issues come last on their day, as when they are posted.
            var issues = group.Select(l => new CostingMove(l.Id, voucher.PostingDate, false, l.Quantity!.Value, 0m, long.MaxValue - 100_000 + l.LineNo));
            var costs = StockCosting.MovingAverage(openingQuantity, openingAmount, movements.Select(m => Move(m, lockDate)).Concat(issues));
            estimates.AddRange(group.Select(l => (l.LineNo, new CostEstimate(roles.Value[PostingRole.CostOfGoodsSold], account.Value, costs[l.Id]))));
        }

        return Result.Success<IReadOnlyList<CostEstimate>>(estimates.OrderBy(e => e.LineNo).Select(e => e.Cost).Where(c => c.Amount > 0m).ToList());
    }

    /// <summary>Writes the movements of a voucher being posted and prices the issues. Saves changes.</summary>
    public static async Task<Result> ApplyAsync(
        IDatasetDbContext db, PostingAccountResolver resolver, Voucher voucher, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var lines = StockLines(voucher);
        if (lines.Count == 0)
        {
            return Result.Success();
        }

        var receipt = voucher.Type == VoucherType.PurchaseInvoice;
        var values = receipt ? ReceiptValues(voucher, lines) : [];
        var sequence = now.UtcTicks;
        foreach (var line in lines)
        {
            Guid accountId;
            if (receipt)
            {
                accountId = line.DebitAccountId;
            }
            else
            {
                var found = await InventoryAccountAsync(db, resolver, line.ItemId!.Value, line.WarehouseId!.Value, voucher.PostingDate, cancellationToken);
                if (found.IsFailure)
                {
                    return Result.Failure(found.Error!);
                }

                accountId = found.Value;
            }

            db.StockMovements.Add(StockMovement.Create(
                voucher.Id, line.Id, voucher.PostingDate, line.ItemId!.Value, line.WarehouseId!.Value, accountId,
                receipt, line.Quantity!.Value, receipt ? values[line.Id] : 0m, sequence + line.LineNo));
        }

        await db.SaveChangesAsync(cancellationToken);
        var keys = lines.Select(l => (l.ItemId!.Value, l.WarehouseId!.Value)).Distinct().ToList();
        return await RepriceAsync(db, resolver, keys, voucher.PostingDate, voucher.Id, cancellationToken);
    }

    /// <summary>Removes the movements and cost lines of a voucher being unposted and reprices what came after. Saves changes.</summary>
    public static async Task<Result> RemoveAsync(IDatasetDbContext db, PostingAccountResolver resolver, Voucher voucher, CancellationToken cancellationToken)
    {
        var movements = await db.StockMovements.Where(m => m.VoucherId == voucher.Id).ToListAsync(cancellationToken);
        var costLines = await db.VoucherLines.Where(l => l.VoucherId == voucher.Id && l.Kind == VoucherLineKind.Cost).ToListAsync(cancellationToken);
        if (movements.Count == 0 && costLines.Count == 0)
        {
            return Result.Success();
        }

        db.StockMovements.RemoveRange(movements);
        db.VoucherLines.RemoveRange(costLines);
        await db.SaveChangesAsync(cancellationToken);
        var keys = movements.Select(m => (m.ItemId, m.WarehouseId)).Distinct().ToList();
        return await RepriceAsync(db, resolver, keys, voucher.PostingDate, null, cancellationToken);
    }

    /// <summary>
    /// Prices issues after movements changed. Moving average recalculates every open issue from <paramref name="from"/>;
    /// period average only gives the new voucher a provisional price and marks that month and later as not yet calculated.
    /// </summary>
    public static async Task<Result> RepriceAsync(
        IDatasetDbContext db,
        PostingAccountResolver resolver,
        IReadOnlyList<(Guid ItemId, Guid WarehouseId)> keys,
        DateOnly from,
        Guid? newVoucherId,
        CancellationToken cancellationToken)
    {
        var policy = await StockPolicy.LoadAsync(db, from, cancellationToken);
        var lockDate = (await db.PeriodLock.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.LockDate;
        var changed = new HashSet<Guid>();
        foreach (var (itemId, warehouseId) in keys)
        {
            var (openingQuantity, openingAmount) = await OpeningAsync(db, itemId, warehouseId, cancellationToken);
            var movements = await db.StockMovements.Where(m => m.ItemId == itemId && m.WarehouseId == warehouseId).ToListAsync(cancellationToken);
            var costs = StockCosting.MovingAverage(openingQuantity, openingAmount, movements.Select(m => Move(m, lockDate)));
            var periodAverage = policy.Method == InventoryCostingMethod.PeriodAverage;
            foreach (var movement in movements.Where(m => !m.IsReceipt && !(lockDate is { } locked && m.PostingDate <= locked)))
            {
                var isNew = movement.VoucherId == newVoucherId;
                if (periodAverage && !isNew)
                {
                    if (movement.PostingDate >= new DateOnly(from.Year, from.Month, 1) && !movement.IsCostProvisional)
                    {
                        movement.SetCost(movement.Amount, true);
                    }

                    continue;
                }

                if (movement.PostingDate < from && !isNew)
                {
                    continue;
                }

                var cost = costs[movement.Id];
                if (cost != movement.Amount || isNew)
                {
                    changed.Add(movement.VoucherId);
                }

                movement.SetCost(cost, periodAverage);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return await RebuildCostLinesAsync(db, resolver, changed, cancellationToken);
    }

    /// <summary>Rewrites the Cost lines (632 / inventory) and their ledger rows of the given sales vouchers. Saves changes.</summary>
    public static async Task<Result> RebuildCostLinesAsync(
        IDatasetDbContext db, PostingAccountResolver resolver, IReadOnlyCollection<Guid> voucherIds, CancellationToken cancellationToken)
    {
        foreach (var voucherId in voucherIds)
        {
            var voucher = await db.Vouchers.SingleAsync(v => v.Id == voucherId, cancellationToken);
            if (voucher.Type != VoucherType.SalesInvoice)
            {
                continue;
            }

            var roles = await resolver.ResolveAsync(db, voucher.PostingDate, [PostingRole.CostOfGoodsSold], cancellationToken);
            if (roles.IsFailure)
            {
                return Result.Failure(roles.Error!);
            }

            var lines = await db.VoucherLines.Where(l => l.VoucherId == voucherId).ToListAsync(cancellationToken);
            var lastLineNo = lines.Where(l => l.Kind != VoucherLineKind.Cost).Max(l => l.LineNo);
            db.LedgerEntries.RemoveRange(await db.LedgerEntries
                .Where(e => e.VoucherId == voucherId && e.Seq > (lastLineNo * 2))
                .ToListAsync(cancellationToken));
            db.VoucherLines.RemoveRange(lines.Where(l => l.Kind == VoucherLineKind.Cost));
            await db.SaveChangesAsync(cancellationToken);

            var movements = await db.StockMovements.AsNoTracking()
                .Where(m => m.VoucherId == voucherId && !m.IsReceipt && m.Amount > 0m)
                .OrderBy(m => m.Sequence)
                .ToListAsync(cancellationToken);
            var lineNo = lastLineNo;
            foreach (var movement in movements)
            {
                var source = lines.FirstOrDefault(l => l.Id == movement.VoucherLineId);
                var cost = VoucherLine.CreateCost(voucherId, ++lineNo, new VoucherLineInput(
                    roles.Value[PostingRole.CostOfGoodsSold], movement.AccountId, movement.Amount,
                    ItemId: movement.ItemId, Description: StockTexts.CostDescription,
                    ItemName: source?.ItemName, Quantity: movement.Quantity, UnitName: source?.UnitName,
                    WarehouseId: movement.WarehouseId));
                db.VoucherLines.Add(cost);
                db.LedgerEntries.AddRange(LedgerEntry.FromLine(voucher, cost));
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }

    internal static CostingMove Move(StockMovement m, DateOnly? lockDate) =>
        new(m.Id, m.PostingDate, m.IsReceipt, m.Quantity, m.Amount, m.Sequence, lockDate is { } locked && m.PostingDate <= locked);

    internal static async Task<(decimal Quantity, decimal Amount)> OpeningAsync(IDatasetDbContext db, Guid itemId, Guid warehouseId, CancellationToken cancellationToken)
    {
        var opening = await db.OpeningStocks.AsNoTracking()
            .SingleOrDefaultAsync(o => o.ItemId == itemId && o.WarehouseId == warehouseId, cancellationToken);
        return (opening?.Quantity ?? 0m, opening?.Amount ?? 0m);
    }

    internal static Task<Dictionary<Guid, string>> WarehouseNamesAsync(IDatasetDbContext db, CancellationToken cancellationToken) =>
        db.CatalogItems.AsNoTracking().Where(c => c.CatalogType == "warehouses").ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);

    private static async Task<List<CostingMove>> MovesAsync(IDatasetDbContext db, Guid itemId, Guid warehouseId, CancellationToken cancellationToken)
    {
        var movements = await db.StockMovements.AsNoTracking().Where(m => m.ItemId == itemId && m.WarehouseId == warehouseId).ToListAsync(cancellationToken);
        return movements.Select(m => Move(m, null)).ToList();
    }

    /// <summary>Receipt value of each line: its amount plus its share of tax that may not be claimed (ADR-045), booked on the same account.</summary>
    private static Dictionary<Guid, decimal> ReceiptValues(Voucher voucher, List<VoucherLine> stockLines)
    {
        var values = stockLines.ToDictionary(l => l.Id, l => l.Amount);
        var mains = voucher.Lines.Where(l => l.Kind == VoucherLineKind.Main).OrderBy(l => l.LineNo).ToList();
        var extra = voucher.Lines.Where(l => l.Kind == VoucherLineKind.Tax && mains.Any(m => m.DebitAccountId == l.DebitAccountId)).ToList();
        foreach (var group in extra.GroupBy(l => (l.DebitAccountId, l.VatKey)))
        {
            // The tax of a rate belongs to the lines taxed at it (ADR-063).
            var targets = stockLines.Where(l => l.DebitAccountId == group.Key.DebitAccountId).ToList();
            if (targets.Any(l => l.VatKey == group.Key.VatKey))
            {
                targets = targets.Where(l => l.VatKey == group.Key.VatKey).ToList();
            }

            var tax = group.Sum(l => l.Amount);
            var goods = targets.Sum(l => l.Amount);
            if (targets.Count == 0 || goods <= 0m)
            {
                continue;
            }

            var left = tax;
            for (var i = 0; i < targets.Count; i++)
            {
                var share = i == targets.Count - 1 ? left : Math.Round(tax * targets[i].Amount / goods, 0, MidpointRounding.AwayFromZero);
                values[targets[i].Id] += share;
                left -= share;
            }
        }

        return values;
    }

    /// <summary>The account the goods were last received on; else the item's own inventory account; else the regime's account of its kind.</summary>
    internal static async Task<Result<Guid>> InventoryAccountAsync(
        IDatasetDbContext db, PostingAccountResolver resolver, Guid itemId, Guid warehouseId, DateOnly date, CancellationToken cancellationToken)
    {
        var received = await db.StockMovements.AsNoTracking()
            .Where(m => m.ItemId == itemId && m.WarehouseId == warehouseId && m.IsReceipt && m.PostingDate <= date)
            .OrderByDescending(m => m.PostingDate).ThenByDescending(m => m.Sequence)
            .Select(m => (Guid?)m.AccountId)
            .FirstOrDefaultAsync(cancellationToken);
        if (received is { } receivedId)
        {
            return Result.Success(receivedId);
        }

        var item = await db.Items.AsNoTracking().SingleAsync(i => i.Id == itemId, cancellationToken);
        if (item.PurchaseAccountId is { } ownId
            && await db.Accounts.AsNoTracking().AnyAsync(a => a.Id == ownId && a.Number.StartsWith("15"), cancellationToken))
        {
            return Result.Success(ownId);
        }

        var role = item.Kind switch
        {
            ItemKind.Material => PostingRole.MaterialInventory,
            ItemKind.Tool => PostingRole.ToolInventory,
            ItemKind.FinishedProduct => PostingRole.FinishedGoodsInventory,
            _ => PostingRole.GoodsInventory,
        };
        var resolved = await resolver.ResolveAsync(db, date, [role], cancellationToken);
        return resolved.IsFailure ? resolved.Error! : Result.Success(resolved.Value[role]);
    }
}

internal static class StockTexts
{
    public const string PeriodicNotSupported = "Bộ dữ liệu dùng kiểm kê định kỳ, chưa hỗ trợ nhập xuất kho. Hãy chọn \"Không qua kho\".";
    public const string MethodNotSupported = "Chưa hỗ trợ giá xuất kho nhập trước xuất trước và đích danh. Hãy chọn \"Không qua kho\" hoặc đổi phương pháp trong Tùy chọn.";
    public const string LineNeedsItemAndQuantity = "Dòng {0}: hàng qua kho phải có mã hàng và số lượng.";
    public const string ServiceNotStocked = "Dòng {0}: {1} là dịch vụ, không nhập xuất kho.";
    public const string WarehouseMissing = "Dòng {0}: kho không còn trong danh mục.";
    public const string NotEnoughStock = "Mã {0} tại kho {1}: xuất quá tồn, thiếu {2:#,##0.####}.";
    public const string CostDescription = "Giá vốn hàng bán";
    public const string LockedPeriod = "Kỳ đã khóa sổ, không tính lại giá xuất kho.";
    public const string EarlierMonthNotCalculated = "Còn phiếu xuất giá tạm ở tháng {0:00}/{1}. Hãy tính giá tháng đó trước.";
    public const string NotPeriodAverage = "Chỉ phương pháp bình quân cuối kỳ cần tính giá xuất kho.";
    public const string OpeningLocked = "Ngày bắt đầu hạch toán đã khóa sổ, không sửa được tồn đầu kỳ.";
    public const string OpeningExists = "Mã hàng này đã có tồn đầu ở kho đã chọn.";
    public const string OpeningNotFound = "Không tìm thấy dòng tồn đầu kỳ.";
    public const string OpeningService = "Dịch vụ không có tồn kho.";
}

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

/// <summary>
/// One entry the stock costing would add: cost of goods sold against the inventory account for a sold line, or the value
/// difference of a returned line. A stock issue voucher books the cost of its line on the account chosen there.
/// </summary>
public sealed record CostEstimate(Guid DebitAccountId, Guid CreditAccountId, decimal Amount, Guid? PartnerId = null);

/// <summary>
/// What the stock costing would do for a draft: the entries it would add and, for a warehouse transfer (which may add
/// none), the value of the goods it would move.
/// </summary>
public sealed record StockEstimate(IReadOnlyList<CostEstimate> Entries, decimal? TransferValue = null);

/// <summary>
/// The stock side of posting a purchase or sales voucher, a return, a purchase allowance or discount, or a stock voucher
/// (ADR-074, whose issue cost goes to the account chosen on its line instead of cost of goods sold): lines with a
/// warehouse write receipts, issues or (for an allowance) value-only issues; issues and customer returns are priced, and
/// the cost of goods sold (reduced by a customer return; on a purchase return or allowance, the difference between what
/// the voucher credits to inventory and what is taken from stock) is booked as Cost lines on the voucher. A warehouse
/// transfer (ADR-075) writes an issue at the source and a receipt of the same value at the target, and books a Cost line
/// only when the two keep the goods on different accounts.
/// </summary>
public static class StockPosting
{
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    private static bool IsPurchaseReturn(Voucher voucher) =>
        voucher.Type == VoucherType.PurchaseAdjustment && voucher.AdjustmentKind == AdjustmentKind.Return;

    /// <summary>A trade discount or allowance from a supplier; a correction is not one.</summary>
    private static bool IsPurchaseAllowance(Voucher voucher) =>
        voucher.Type == VoucherType.PurchaseAdjustment && voucher.AdjustmentKind is AdjustmentKind.Allowance or AdjustmentKind.Discount;

    private static bool IsSalesReturn(Voucher voucher) =>
        voucher.Type == VoucherType.SalesAdjustment && voucher.AdjustmentKind == AdjustmentKind.Return;

    /// <summary>Movements whose amount the costing sets: issues, goods a customer returns and goods arriving by transfer.</summary>
    internal static bool IsPriced(StockMovement m) => !m.IsReceipt || m.SourceMovementId != null || m.TransferMovementId != null;

    private static bool IsStockIssue(Voucher voucher) => voucher.Type == VoucherType.StockIssue;

    private static bool IsTransfer(Voucher voucher) => voucher.Type == VoucherType.StockTransfer;

    private static List<VoucherLine> StockLines(Voucher voucher)
    {
        var entered = IsStockIssue(voucher) ? VoucherLineKind.StockIssue
            : IsTransfer(voucher) ? VoucherLineKind.StockTransfer
            : VoucherLineKind.Main;
        return voucher.Type is VoucherType.PurchaseInvoice or VoucherType.SalesInvoice || VoucherTypeInfo.IsStockVoucher(voucher.Type)
            || IsPurchaseReturn(voucher) || IsSalesReturn(voucher) || IsPurchaseAllowance(voucher)
            ? voucher.Lines.Where(l => l.Kind == entered && l.WarehouseId != null).OrderBy(l => l.LineNo).ToList()
            : [];
    }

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
        // A stock voucher has no "Không qua kho" to fall back on.
        var isStockVoucher = VoucherTypeInfo.IsStockVoucher(voucher.Type);
        if (policy.System == InventorySystem.Periodic)
        {
            errors.Add(new VoucherIssue("stock.periodic", isStockVoucher ? StockTexts.PeriodicNoStockVoucher : StockTexts.PeriodicNotSupported));
        }
        else if (policy.Method is InventoryCostingMethod.Fifo or InventoryCostingMethod.SpecificIdentification)
        {
            errors.Add(new VoucherIssue("stock.method", isStockVoucher ? StockTexts.MethodNoStockVoucher : StockTexts.MethodNotSupported));
        }

        var isAllowance = IsPurchaseAllowance(voucher);
        var itemIds = lines.Where(l => l.ItemId != null).Select(l => l.ItemId!.Value).Distinct().ToList();
        var items = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, cancellationToken);
        var warehouses = await WarehouseNamesAsync(db, cancellationToken);
        foreach (var line in lines)
        {
            if (line.ItemId is not { } itemId || !items.TryGetValue(itemId, out var item) || (!isAllowance && line.Quantity is not > 0m))
            {
                errors.Add(new VoucherIssue("stock.line_incomplete", string.Format(Vietnamese, StockTexts.LineNeedsItemAndQuantity, line.LineNo)));
            }
            else if (item.Kind == ItemKind.Service)
            {
                errors.Add(new VoucherIssue("stock.service", string.Format(Vietnamese, StockTexts.ServiceNotStocked, line.LineNo, item.Code)));
            }
            else if (!warehouses.ContainsKey(line.WarehouseId!.Value) || (line.ToWarehouseId is { } to && !warehouses.ContainsKey(to)))
            {
                errors.Add(new VoucherIssue("stock.warehouse", string.Format(Vietnamese, StockTexts.WarehouseMissing, line.LineNo)));
            }
        }

        var isReturn = IsPurchaseReturn(voucher);
        var isSalesReturn = IsSalesReturn(voucher);
        var isIssue = IsStockIssue(voucher);
        var isTransfer = IsTransfer(voucher);
        if (errors.Count > 0 || (voucher.Type != VoucherType.SalesInvoice && !isIssue && !isTransfer && !isReturn && !isSalesReturn && !isAllowance))
        {
            return new StockCheck(errors, warnings);
        }

        if (isReturn || isSalesReturn || isAllowance)
        {
            await CheckReturnSourcesAsync(db, voucher, lines, items, errors, cancellationToken);
        }

        if (isIssue)
        {
            await CheckIssueAccountsAsync(db, resolver, voucher, lines, errors, cancellationToken);
        }
        else if (isTransfer)
        {
            foreach (var line in lines)
            {
                var accounts = await TransferAccountsAsync(
                    db, resolver, line.ItemId!.Value, line.WarehouseId!.Value, line.ToWarehouseId!.Value, voucher.PostingDate, cancellationToken);
                if (accounts.IsFailure)
                {
                    errors.Add(new VoucherIssue(accounts.Error!.Code, accounts.Error.Message));
                }
            }
        }
        else
        {
            var roles = await resolver.ResolveAsync(db, voucher.PostingDate, [PostingRole.CostOfGoodsSold], cancellationToken);
            if (roles.IsFailure)
            {
                errors.Add(new VoucherIssue(roles.Error!.Code, roles.Error.Message));
            }
        }

        // Goods coming back from a customer are a receipt, and an allowance moves no goods: neither can leave the stock short.
        foreach (var group in lines.Where(_ => !isSalesReturn && !isAllowance).GroupBy(l => (Item: l.ItemId!.Value, Warehouse: l.WarehouseId!.Value)))
        {
            var (openingQuantity, _) = await OpeningAsync(db, group.Key.Item, group.Key.Warehouse, cancellationToken);
            var moves = await MovesAsync(db, group.Key.Item, group.Key.Warehouse, cancellationToken);
            var issue = group.Sum(l => l.Quantity!.Value);
            moves.Add(new CostingMove(Guid.NewGuid(), voucher.PostingDate, false, issue, 0m, long.MaxValue, IsTransfer: isTransfer));
            var lowest = StockCosting.LowestQuantity(openingQuantity, moves, voucher.PostingDate);
            if (lowest < 0m)
            {
                var message = string.Format(Vietnamese, StockTexts.NotEnoughStock, items[group.Key.Item].Code, warehouses[group.Key.Warehouse], -lowest);
                (policy.AllowNegative ? warnings : errors).Add(new VoucherIssue("stock.negative", message));
            }
        }

        return new StockCheck(errors, warnings);
    }

    /// <summary>The account taking the cost of a stock issue line must not be the one the goods come off.</summary>
    private static async Task CheckIssueAccountsAsync(
        IDatasetDbContext db, PostingAccountResolver resolver, Voucher voucher, List<VoucherLine> lines,
        List<VoucherIssue> errors, CancellationToken cancellationToken)
    {
        foreach (var line in lines)
        {
            var account = await InventoryAccountAsync(db, resolver, line.ItemId!.Value, line.WarehouseId!.Value, voucher.PostingDate, cancellationToken);
            if (account.IsFailure)
            {
                errors.Add(new VoucherIssue(account.Error!.Code, account.Error.Message));
            }
            else if (account.Value == line.DebitAccountId)
            {
                errors.Add(new VoucherIssue("stock.issue_account", string.Format(Vietnamese, StockTexts.IssueAccountIsInventory, line.LineNo)));
            }
        }
    }

    /// <summary>
    /// A returned or allowance line must still match the line of the original invoice it was taken from; a return is also
    /// limited to the quantity left.
    /// </summary>
    private static async Task CheckReturnSourcesAsync(
        IDatasetDbContext db, Voucher voucher, List<VoucherLine> lines, Dictionary<Guid, Item> items,
        List<VoucherIssue> errors, CancellationToken cancellationToken)
    {
        var sourceIds = lines.Where(l => l.SourceLineId != null).Select(l => l.SourceLineId!.Value).Distinct().ToList();
        var sources = await db.VoucherLines.AsNoTracking()
            .Where(l => sourceIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, cancellationToken);
        var isSalesReturn = IsSalesReturn(voucher);
        var sold = isSalesReturn ? await SaleIssuesAsync(db, voucher, lines, cancellationToken) : [];
        var matched = new List<VoucherLine>();
        foreach (var line in lines)
        {
            if (line.SourceLineId is { } id && sources.TryGetValue(id, out var source)
                && source.VoucherId == voucher.ParentVoucherId && source.Kind == VoucherLineKind.Main
                && source.ItemId == line.ItemId && source.WarehouseId == line.WarehouseId
                && (isSalesReturn ? sold.ContainsKey(id) : source.DebitAccountId == line.CreditAccountId))
            {
                matched.Add(line);
            }
            else
            {
                errors.Add(new VoucherIssue("stock.return_source", string.Format(Vietnamese, StockTexts.ReturnSourceMissing, line.LineNo)));
            }
        }

        if (IsPurchaseAllowance(voucher))
        {
            return;
        }

        var returned = await (
            from other in db.Vouchers.AsNoTracking()
            join l in db.VoucherLines.AsNoTracking() on other.Id equals l.VoucherId
            where other.Id != voucher.Id && other.Type == voucher.Type && other.Status == VoucherStatus.Posted
                && l.SourceLineId != null && sourceIds.Contains(l.SourceLineId.Value)
            select new { SourceLineId = l.SourceLineId!.Value, l.Quantity }).ToListAsync(cancellationToken);
        foreach (var group in matched.GroupBy(l => l.SourceLineId!.Value))
        {
            var left = (sources[group.Key].Quantity ?? 0m) - returned.Where(r => r.SourceLineId == group.Key).Sum(r => r.Quantity ?? 0m);
            if (group.Sum(l => l.Quantity!.Value) > left)
            {
                var first = group.First();
                errors.Add(new VoucherIssue(
                    "stock.return_quantity",
                    string.Format(Vietnamese, StockTexts.ReturnTooMany, first.LineNo, items[first.ItemId!.Value].Code, Math.Max(left, 0m))));
            }
        }
    }

    /// <summary>
    /// By allowance line id, the units each line is for: what its source line bought less what purchase returns posted up to
    /// the allowance's date took back (ADR-072).
    /// </summary>
    private static async Task<Dictionary<Guid, decimal>> AllowanceQuantitiesAsync(
        IDatasetDbContext db, Voucher voucher, List<VoucherLine> lines, CancellationToken cancellationToken)
    {
        var sourceIds = lines.Select(l => l.SourceLineId!.Value).Distinct().ToList();
        var bought = await db.VoucherLines.AsNoTracking()
            .Where(l => sourceIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => l.Quantity ?? 0m, cancellationToken);
        var returned = await (
            from other in db.Vouchers.AsNoTracking()
            join l in db.VoucherLines.AsNoTracking() on other.Id equals l.VoucherId
            where other.Type == VoucherType.PurchaseAdjustment && other.AdjustmentKind == AdjustmentKind.Return
                && other.Status == VoucherStatus.Posted && other.PostingDate <= voucher.PostingDate
                && l.SourceLineId != null && sourceIds.Contains(l.SourceLineId.Value)
            select new { SourceLineId = l.SourceLineId!.Value, l.Quantity }).ToListAsync(cancellationToken);
        return lines.ToDictionary(
            l => l.Id,
            l => Math.Max(bought[l.SourceLineId!.Value] - returned.Where(r => r.SourceLineId == l.SourceLineId).Sum(r => r.Quantity ?? 0m), 0m));
    }

    /// <summary>The issues of the original sale that the lines of a sales return point to, by source line id.</summary>
    private static async Task<Dictionary<Guid, StockMovement>> SaleIssuesAsync(
        IDatasetDbContext db, Voucher voucher, List<VoucherLine> lines, CancellationToken cancellationToken)
    {
        var sourceIds = lines.Where(l => l.SourceLineId != null).Select(l => l.SourceLineId!.Value).Distinct().ToList();
        return await db.StockMovements.AsNoTracking()
            .Where(m => m.VoucherId == voucher.ParentVoucherId && !m.IsReceipt && sourceIds.Contains(m.VoucherLineId))
            .ToDictionaryAsync(m => m.VoucherLineId, cancellationToken);
    }

    /// <summary>
    /// The entries the stock costing of a draft sale, stock issue, transfer, return or purchase allowance would add if posted now,
    /// at most one per stock line; nothing is written. Call it only when <see cref="CheckAsync"/> found no error.
    /// </summary>
    public static async Task<Result<StockEstimate>> EstimateCostAsync(
        IDatasetDbContext db, PostingAccountResolver resolver, Voucher voucher, CancellationToken cancellationToken)
    {
        var lines = StockLines(voucher);
        var isReturn = IsPurchaseReturn(voucher);
        var isSalesReturn = IsSalesReturn(voucher);
        var isAllowance = IsPurchaseAllowance(voucher);
        var isIssue = IsStockIssue(voucher);
        var isTransfer = IsTransfer(voucher);
        if (lines.Count == 0 || (voucher.Type != VoucherType.SalesInvoice && !isIssue && !isTransfer && !isReturn && !isSalesReturn && !isAllowance))
        {
            return Result.Success(new StockEstimate([]));
        }

        var costOfGoods = Guid.Empty;
        if (!isIssue && !isTransfer)
        {
            var roles = await resolver.ResolveAsync(db, voucher.PostingDate, [PostingRole.CostOfGoodsSold], cancellationToken);
            if (roles.IsFailure)
            {
                return roles.Error!;
            }

            costOfGoods = roles.Value[PostingRole.CostOfGoodsSold];
        }

        var lockDate = (await db.PeriodLock.AsNoTracking().SingleOrDefaultAsync(cancellationToken))?.LockDate;
        var returnValues = isReturn || isAllowance ? LineValues(voucher, lines, l => l.CreditAccountId) : [];
        var allowances = isAllowance ? await AllowanceQuantitiesAsync(db, voucher, lines, cancellationToken) : [];
        var estimates = new List<(int LineNo, CostEstimate Cost)>();
        var moved = 0m;
        var sold = isSalesReturn ? await SaleIssuesAsync(db, voucher, lines, cancellationToken) : [];
        var periodAverage = isSalesReturn
            && (await StockPolicy.LoadAsync(db, voucher.PostingDate, cancellationToken)).Method == InventoryCostingMethod.PeriodAverage;
        foreach (var group in lines.GroupBy(l => (Item: l.ItemId!.Value, Warehouse: l.WarehouseId!.Value)))
        {
            var account = Guid.Empty;
            var targets = new Dictionary<Guid, (Guid Source, Guid Target)>();
            if (isTransfer)
            {
                foreach (var line in group)
                {
                    var found = await TransferAccountsAsync(
                        db, resolver, group.Key.Item, group.Key.Warehouse, line.ToWarehouseId!.Value, voucher.PostingDate, cancellationToken);
                    if (found.IsFailure)
                    {
                        return found.Error!;
                    }

                    targets[line.Id] = found.Value;
                }
            }
            else if (!isReturn && !isSalesReturn && !isAllowance)
            {
                var found = await InventoryAccountAsync(db, resolver, group.Key.Item, group.Key.Warehouse, voucher.PostingDate, cancellationToken);
                if (found.IsFailure)
                {
                    return found.Error!;
                }

                account = found.Value;
            }

            var stock = await ConnectedStockAsync(db.StockMovements.AsNoTracking(), db, group.Key.Item, [group.Key.Warehouse], cancellationToken);

            // The new movements come last on their day, as when they are posted.
            var added = group.Select(l => new CostingMove(
                l.Id, voucher.PostingDate, isSalesReturn, isAllowance ? 0m : l.Quantity!.Value, 0m, long.MaxValue - 100_000 + l.LineNo,
                ReturnValue: isReturn || isAllowance ? returnValues[l.Id] : null,
                SourceId: isSalesReturn ? sold[l.SourceLineId!.Value].Id : null,
                AllowanceQuantity: isAllowance ? allowances[l.Id] : null,
                WarehouseId: group.Key.Warehouse,
                IsTransfer: isTransfer));

            // Under the period average a return takes the cost booked on its sale, not a moving average of it.
            var posted = Moves(stock.Movements, lockDate).Select(m => periodAverage ? m with { KeepCost = true } : m);
            var costs = StockCosting.MovingAverage(stock.Openings, posted.Concat(added));
            if (isTransfer)
            {
                moved += group.Sum(l => costs[l.Id]);
                estimates.AddRange(group.Where(l => targets[l.Id].Source != targets[l.Id].Target)
                    .Select(l => (l.LineNo, new CostEstimate(targets[l.Id].Target, targets[l.Id].Source, costs[l.Id]))));
                continue;
            }

            estimates.AddRange(group.Select(l => (l.LineNo,
                isSalesReturn ? new CostEstimate(sold[l.SourceLineId!.Value].AccountId, costOfGoods, costs[l.Id])
                : isReturn || isAllowance ? Difference(costOfGoods, l.CreditAccountId, returnValues[l.Id] - costs[l.Id])
                : isIssue ? new CostEstimate(l.DebitAccountId, account, costs[l.Id], l.PartnerId)
                : new CostEstimate(costOfGoods, account, costs[l.Id]))));
        }

        return Result.Success(new StockEstimate(
            estimates.OrderBy(e => e.LineNo).Select(e => e.Cost).Where(c => c.Amount > 0m).ToList(), isTransfer ? moved : null));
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

        var receipt = voucher.Type is VoucherType.PurchaseInvoice or VoucherType.StockReceipt;
        var isReturn = IsPurchaseReturn(voucher);
        var isSalesReturn = IsSalesReturn(voucher);
        var sold = isSalesReturn ? await SaleIssuesAsync(db, voucher, lines, cancellationToken) : [];
        var isAllowance = IsPurchaseAllowance(voucher);
        var values = receipt ? LineValues(voucher, lines, l => l.DebitAccountId)
            : isReturn || isAllowance ? LineValues(voucher, lines, l => l.CreditAccountId)
            : [];
        var allowances = isAllowance ? await AllowanceQuantitiesAsync(db, voucher, lines, cancellationToken) : [];
        var sequence = now.UtcTicks;
        foreach (var line in lines)
        {
            if (IsTransfer(voucher))
            {
                var accounts = await TransferAccountsAsync(
                    db, resolver, line.ItemId!.Value, line.WarehouseId!.Value, line.ToWarehouseId!.Value, voucher.PostingDate, cancellationToken);
                if (accounts.IsFailure)
                {
                    return Result.Failure(accounts.Error!);
                }

                var issued = StockMovement.Create(
                    voucher.Id, line.Id, voucher.PostingDate, line.ItemId!.Value, line.WarehouseId!.Value, accounts.Value.Source,
                    false, line.Quantity!.Value, 0m, sequence + (2 * line.LineNo));
                db.StockMovements.Add(issued);
                db.StockMovements.Add(StockMovement.Create(
                    voucher.Id, line.Id, voucher.PostingDate, line.ItemId!.Value, line.ToWarehouseId!.Value, accounts.Value.Target,
                    true, line.Quantity!.Value, 0m, sequence + (2 * line.LineNo) + 1, transferMovementId: issued.Id));
                continue;
            }

            var sale = isSalesReturn ? sold[line.SourceLineId!.Value] : null;
            Guid accountId;
            if (sale is not null)
            {
                accountId = sale.AccountId;
            }
            else if (receipt)
            {
                accountId = line.DebitAccountId;
            }
            else if (isReturn || isAllowance)
            {
                accountId = line.CreditAccountId;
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
                receipt || isSalesReturn, isAllowance ? 0m : line.Quantity!.Value, receipt || isReturn ? values[line.Id] : 0m, sequence + line.LineNo,
                isReturn || isAllowance ? values[line.Id] : null, sale?.Id, isAllowance ? allowances[line.Id] : null));
        }

        await db.SaveChangesAsync(cancellationToken);
        var keys = lines.Select(l => (l.ItemId!.Value, l.WarehouseId!.Value))
            .Concat(lines.Where(l => l.ToWarehouseId != null).Select(l => (l.ItemId!.Value, l.ToWarehouseId!.Value)))
            .Distinct().ToList();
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
    /// Prices issues, customer returns and transfer receipts after movements changed, in the warehouses of
    /// <paramref name="keys"/> and those linked to them by transfers of the item. Moving average recalculates every open one from
    /// <paramref name="from"/>; period average only gives the new voucher a provisional price and marks that month and later as not yet calculated.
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
        foreach (var item in keys.GroupBy(k => k.ItemId))
        {
            var (movements, openings) = await ConnectedStockAsync(
                db.StockMovements, db, item.Key, item.Select(k => k.WarehouseId), cancellationToken);
            var costs = StockCosting.MovingAverage(openings, Moves(movements, lockDate));
            var periodAverage = policy.Method == InventoryCostingMethod.PeriodAverage;

            // Under the period average a new return takes the cost booked on its sale, not a moving average of it.
            var booked = periodAverage && movements.Any(m => m.VoucherId == newVoucherId && m.SourceMovementId != null)
                ? StockCosting.MovingAverage(
                    openings,
                    Moves(movements, null).Zip(movements, (move, m) => move with { KeepCost = m.VoucherId != newVoucherId }))
                : null;
            foreach (var movement in movements.Where(m => IsPriced(m) && !(lockDate is { } locked && m.PostingDate <= locked)))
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

                var cost = booked is not null && movement.SourceMovementId != null ? booked[movement.Id] : costs[movement.Id];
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

    /// <summary>
    /// Rewrites the Cost lines and their ledger rows of the given vouchers: 632 / inventory on a sale, inventory / 632 on
    /// a sales return, the value difference between 632 and inventory on a purchase return or allowance, the chosen
    /// account / inventory on a stock issue, and target / source inventory on a transfer between two accounts. The total of a
    /// stock issue or transfer becomes the value of the goods taken out. Saves changes.
    /// </summary>
    public static async Task<Result> RebuildCostLinesAsync(
        IDatasetDbContext db, PostingAccountResolver resolver, IReadOnlyCollection<Guid> voucherIds, CancellationToken cancellationToken)
    {
        foreach (var voucherId in voucherIds)
        {
            var voucher = await db.Vouchers.SingleAsync(v => v.Id == voucherId, cancellationToken);
            var isReturn = IsPurchaseReturn(voucher);
            var isSalesReturn = IsSalesReturn(voucher);
            var isAllowance = IsPurchaseAllowance(voucher);
            var isIssue = IsStockIssue(voucher);
            var isTransfer = IsTransfer(voucher);
            if (voucher.Type != VoucherType.SalesInvoice && !isIssue && !isTransfer && !isReturn && !isSalesReturn && !isAllowance)
            {
                continue;
            }

            var costOfGoods = Guid.Empty;
            if (!isIssue && !isTransfer)
            {
                var roles = await resolver.ResolveAsync(db, voucher.PostingDate, [PostingRole.CostOfGoodsSold], cancellationToken);
                if (roles.IsFailure)
                {
                    return Result.Failure(roles.Error!);
                }

                costOfGoods = roles.Value[PostingRole.CostOfGoodsSold];
            }

            var lines = await db.VoucherLines.Where(l => l.VoucherId == voucherId).ToListAsync(cancellationToken);
            var lastLineNo = lines.Where(l => l.Kind != VoucherLineKind.Cost).Max(l => l.LineNo);
            db.LedgerEntries.RemoveRange(await db.LedgerEntries
                .Where(e => e.VoucherId == voucherId && e.Seq > (lastLineNo * 2))
                .ToListAsync(cancellationToken));
            db.VoucherLines.RemoveRange(lines.Where(l => l.Kind == VoucherLineKind.Cost));
            await db.SaveChangesAsync(cancellationToken);

            var movements = await db.StockMovements.AsNoTracking()
                .Where(m => m.VoucherId == voucherId && (!m.IsReceipt || m.SourceMovementId != null))
                .OrderBy(m => m.Sequence)
                .ToListAsync(cancellationToken);
            var targets = isTransfer
                ? await db.StockMovements.AsNoTracking()
                    .Where(m => m.VoucherId == voucherId && m.TransferMovementId != null)
                    .ToDictionaryAsync(m => m.TransferMovementId!.Value, m => m.AccountId, cancellationToken)
                : [];
            var lineNo = lastLineNo;
            var total = 0m;
            foreach (var movement in movements)
            {
                var source = lines.FirstOrDefault(l => l.Id == movement.VoucherLineId);
                // Goods that stay on the same account move on the stock card only.
                if (isTransfer && targets[movement.Id] == movement.AccountId)
                {
                    total += movement.Amount;
                    continue;
                }

                var entry = isTransfer
                    ? new CostEstimate(targets[movement.Id], movement.AccountId, movement.Amount)
                    : isIssue
                    ? new CostEstimate(source!.DebitAccountId, movement.AccountId, movement.Amount, source.PartnerId)
                    : isSalesReturn
                    ? new CostEstimate(movement.AccountId, costOfGoods, movement.Amount)
                    : isReturn || isAllowance
                    ? Difference(costOfGoods, movement.AccountId, (movement.ReturnValue ?? movement.Amount) - movement.Amount)
                    : new CostEstimate(costOfGoods, movement.AccountId, movement.Amount);
                if (entry.Amount <= 0m)
                {
                    continue;
                }

                var cost = VoucherLine.CreateCost(voucherId, ++lineNo, new VoucherLineInput(
                    entry.DebitAccountId, entry.CreditAccountId, entry.Amount,
                    PartnerId: entry.PartnerId, CostItemId: isIssue ? source!.CostItemId : null,
                    DepartmentId: isIssue ? source!.DepartmentId : null, DebitBankAccountId: isIssue ? source!.DebitBankAccountId : null,
                    ItemId: movement.ItemId, Description: isIssue ? source!.Description ?? StockTexts.IssueCostDescription
                        : isTransfer ? source!.Description ?? StockTexts.TransferDescription
                        : isSalesReturn ? StockTexts.SalesReturnCostDescription
                        : isReturn ? StockTexts.ReturnDifferenceDescription
                        : isAllowance ? StockTexts.AllowanceCostDescription : StockTexts.CostDescription,
                    ItemName: source?.ItemName, Quantity: isReturn || isAllowance ? null : movement.Quantity, UnitName: source?.UnitName,
                    WarehouseId: movement.WarehouseId, SourceLineId: isIssue || isTransfer ? movement.VoucherLineId : null));
                db.VoucherLines.Add(cost);
                db.LedgerEntries.AddRange(LedgerEntry.FromLine(voucher, cost));
                total += entry.Amount;
            }

            if (isIssue || isTransfer)
            {
                voucher.SetStockCost(total);
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }

    /// <summary>
    /// The movements as the costing sees them. <paramref name="transferIssues"/> are the issues that a transfer receipt
    /// elsewhere points to; null takes them from <paramref name="movements"/>, which must then hold both sides.
    /// </summary>
    internal static IEnumerable<CostingMove> Moves(
        IReadOnlyList<StockMovement> movements, DateOnly? lockDate, IReadOnlySet<Guid>? transferIssues = null)
    {
        var issues = transferIssues ?? movements.Where(m => m.TransferMovementId != null).Select(m => m.TransferMovementId!.Value).ToHashSet();
        return movements.Select(m => new CostingMove(
            m.Id, m.PostingDate, m.IsReceipt, m.Quantity, m.Amount, m.Sequence, lockDate is { } locked && m.PostingDate <= locked, m.ReturnValue,
            m.SourceMovementId, m.AllowanceQuantity, m.WarehouseId, m.TransferMovementId,
            m.TransferMovementId != null || issues.Contains(m.Id)));
    }

    internal static async Task<HashSet<Guid>> TransferIssuesAsync(IDatasetDbContext db, Guid itemId, CancellationToken cancellationToken) =>
        (await db.StockMovements.AsNoTracking()
            .Where(m => m.ItemId == itemId && m.TransferMovementId != null)
            .Select(m => m.TransferMovementId!.Value)
            .ToListAsync(cancellationToken))
        .ToHashSet();

    /// <summary>
    /// The movements and opening stock of one item in <paramref name="warehouseIds"/> and in every warehouse linked to them,
    /// directly or through others, by transfers of the item: their costs depend on each other.
    /// </summary>
    private static async Task<(List<StockMovement> Movements, Dictionary<Guid, (decimal Quantity, decimal Amount)> Openings)> ConnectedStockAsync(
        IQueryable<StockMovement> source, IDatasetDbContext db, Guid itemId, IEnumerable<Guid> warehouseIds, CancellationToken cancellationToken)
    {
        var all = await source.Where(m => m.ItemId == itemId).ToListAsync(cancellationToken);
        var byId = all.ToDictionary(m => m.Id);
        var links = all.Where(m => m.TransferMovementId != null)
            .Select(m => (From: byId[m.TransferMovementId!.Value].WarehouseId, To: m.WarehouseId))
            .Distinct()
            .ToList();
        var connected = warehouseIds.ToHashSet();
        bool grew;
        do
        {
            grew = false;
            foreach (var (from, to) in links)
            {
                if (connected.Contains(from) != connected.Contains(to))
                {
                    connected.Add(from);
                    connected.Add(to);
                    grew = true;
                }
            }
        }
        while (grew);

        var openings = (await db.OpeningStocks.AsNoTracking().Where(o => o.ItemId == itemId).ToListAsync(cancellationToken))
            .Where(o => connected.Contains(o.WarehouseId))
            .ToDictionary(o => o.WarehouseId, o => (o.Quantity, o.Amount));
        return (all.Where(m => connected.Contains(m.WarehouseId)).ToList(), openings);
    }

    /// <summary>
    /// The entry for the difference between what a return or allowance credits to the inventory account and what it takes from stock:
    /// more credited than taken is put back against cost of goods sold, less is taken out to it.
    /// </summary>
    private static CostEstimate Difference(Guid costAccountId, Guid inventoryAccountId, decimal difference) =>
        difference >= 0m
            ? new CostEstimate(inventoryAccountId, costAccountId, difference)
            : new CostEstimate(costAccountId, inventoryAccountId, -difference);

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
        return Moves(movements, null, await TransferIssuesAsync(db, itemId, cancellationToken)).ToList();
    }

    /// <summary>
    /// Stock value of each line of a receipt, purchase return or purchase allowance: its amount plus its share of tax that may not be claimed
    /// (ADR-045), booked on the same account. <paramref name="side"/> is the inventory side of the lines.
    /// </summary>
    private static Dictionary<Guid, decimal> LineValues(Voucher voucher, List<VoucherLine> stockLines, Func<VoucherLine, Guid> side)
    {
        var values = stockLines.ToDictionary(l => l.Id, l => l.Amount);
        var mains = voucher.Lines.Where(l => l.Kind == VoucherLineKind.Main).OrderBy(l => l.LineNo).ToList();
        var extra = voucher.Lines.Where(l => l.Kind == VoucherLineKind.Tax && mains.Any(m => side(m) == side(l))).ToList();
        foreach (var group in extra.GroupBy(l => (Account: side(l), l.VatKey)))
        {
            // The tax of a rate belongs to the lines taxed at it (ADR-063).
            var targets = stockLines.Where(l => side(l) == group.Key.Account).ToList();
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
        if (await LastReceivedAccountAsync(db, itemId, warehouseId, date, cancellationToken) is { } receivedId)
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

    /// <summary>
    /// The inventory accounts of a transfer: at the source as for an issue; at the target the one the goods were last
    /// received on there, else the source's, so that moving goods to a new warehouse books nothing.
    /// </summary>
    internal static async Task<Result<(Guid Source, Guid Target)>> TransferAccountsAsync(
        IDatasetDbContext db, PostingAccountResolver resolver, Guid itemId, Guid fromWarehouseId, Guid toWarehouseId, DateOnly date,
        CancellationToken cancellationToken)
    {
        var source = await InventoryAccountAsync(db, resolver, itemId, fromWarehouseId, date, cancellationToken);
        if (source.IsFailure)
        {
            return source.Error!;
        }

        var target = await LastReceivedAccountAsync(db, itemId, toWarehouseId, date, cancellationToken);
        return Result.Success((source.Value, target ?? source.Value));
    }

    private static Task<Guid?> LastReceivedAccountAsync(
        IDatasetDbContext db, Guid itemId, Guid warehouseId, DateOnly date, CancellationToken cancellationToken) =>
        db.StockMovements.AsNoTracking()
            .Where(m => m.ItemId == itemId && m.WarehouseId == warehouseId && m.IsReceipt && m.SourceMovementId == null && m.PostingDate <= date)
            .OrderByDescending(m => m.PostingDate).ThenByDescending(m => m.Sequence)
            .Select(m => (Guid?)m.AccountId)
            .FirstOrDefaultAsync(cancellationToken);
}

internal static class StockTexts
{
    public const string PeriodicNotSupported = "Bộ dữ liệu dùng kiểm kê định kỳ, chưa hỗ trợ nhập xuất kho. Hãy chọn \"Không qua kho\".";
    public const string MethodNotSupported = "Chưa hỗ trợ giá xuất kho nhập trước xuất trước và đích danh. Hãy chọn \"Không qua kho\" hoặc đổi phương pháp trong Tùy chọn.";
    public const string PeriodicNoStockVoucher = "Bộ dữ liệu dùng kiểm kê định kỳ, chưa hỗ trợ phiếu nhập kho, xuất kho.";
    public const string MethodNoStockVoucher = "Chưa hỗ trợ giá xuất kho nhập trước xuất trước và đích danh. Hãy đổi phương pháp trong Tùy chọn.";
    public const string IssueAccountIsInventory = "Dòng {0}: TK chi phí trùng với TK kho của hàng.";
    public const string IssueCostDescription = "Giá trị hàng xuất kho";
    public const string TransferDescription = "Giá trị hàng chuyển kho";
    public const string LineNeedsItemAndQuantity = "Dòng {0}: hàng qua kho phải có mã hàng và số lượng.";
    public const string ServiceNotStocked = "Dòng {0}: {1} là dịch vụ, không nhập xuất kho.";
    public const string WarehouseMissing = "Dòng {0}: kho không còn trong danh mục.";
    public const string NotEnoughStock = "Mã {0} tại kho {1}: xuất quá tồn, thiếu {2:#,##0.####}.";
    public const string CostDescription = "Giá vốn hàng bán";
    public const string SalesReturnCostDescription = "Giá vốn hàng bán bị trả lại";
    public const string ReturnDifferenceDescription = "Chênh lệch giá trị hàng trả lại";
    public const string AllowanceCostDescription = "Giảm giá phần hàng đã bán";
    public const string ReturnSourceMissing = "Dòng {0}: hãy chọn lại hàng từ hóa đơn gốc.";
    public const string ReturnTooMany = "Dòng {0}: mã {1} chỉ còn trả được {2:#,##0.####}.";
    public const string LockedPeriod = "Kỳ đã khóa sổ, không tính lại giá xuất kho.";
    public const string EarlierMonthNotCalculated = "Còn phiếu xuất giá tạm ở tháng {0:00}/{1}. Hãy tính giá tháng đó trước.";
    public const string NotPeriodAverage = "Chỉ phương pháp bình quân cuối kỳ cần tính giá xuất kho.";
    public const string OpeningLocked = "Ngày bắt đầu hạch toán đã khóa sổ, không sửa được tồn đầu kỳ.";
    public const string OpeningExists = "Mã hàng này đã có tồn đầu ở kho đã chọn.";
    public const string OpeningNotFound = "Không tìm thấy dòng tồn đầu kỳ.";
    public const string OpeningService = "Dịch vụ không có tồn kho.";
}

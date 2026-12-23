using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Inventory;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Invoices;

/// <summary>
/// A line of an invoice whose goods may be returned or (on a purchase) reduced in price. <paramref name="Amount"/> is net of discount. <paramref name="AccountId"/>
/// is the account a purchase return takes the goods off; null on a sale, where the server picks the revenue-deduction account.
/// </summary>
public sealed record ReturnableLineDto(
    Guid LineId,
    int LineNo,
    Guid? ItemId,
    string? ItemCode,
    string? ItemName,
    string? UnitName,
    decimal Quantity,
    decimal Remaining,
    decimal? UnitPrice,
    decimal Amount,
    string? VatKey,
    Guid? AccountId,
    Guid? WarehouseId,
    string? WarehouseName,
    string? Description);

/// <summary>
/// The lines of a posted purchase or sales invoice that have a quantity, with what is left to return after its other returns
/// (drafts included). <paramref name="AdjustmentId"/> is the return being edited, whose quantities do not count. Purchase
/// allowances and discounts pick their lines from the same list, by amount.
/// </summary>
public sealed record GetReturnableLinesQuery(Guid OriginalId, Guid? AdjustmentId);

public sealed class GetReturnableLinesHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<GetReturnableLinesQuery, Result<IReadOnlyList<ReturnableLineDto>>>
{
    public async Task<Result<IReadOnlyList<ReturnableLineDto>>> HandleAsync(
        GetReturnableLinesQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.VoucherView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var original = await db.Vouchers.AsNoTracking().Include(v => v.Lines)
            .SingleOrDefaultAsync(
                v => v.Id == query.OriginalId && (v.Type == VoucherType.PurchaseInvoice || v.Type == VoucherType.SalesInvoice), cancellationToken);
        if (original is null || original.Status != VoucherStatus.Posted)
        {
            return new Error("adjustment.original_invalid", VoucherTexts.AdjustmentOriginalInvalid);
        }

        var lines = original.Lines
            .Where(l => l.Kind == VoucherLineKind.Main && l.Quantity is > 0m)
            .OrderBy(l => l.LineNo)
            .ToList();
        var itemIds = lines.Where(l => l.ItemId != null).Select(l => l.ItemId!.Value).Distinct().ToList();
        var codes = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Code, cancellationToken);
        var warehouses = await StockPosting.WarehouseNamesAsync(db, cancellationToken);
        var taken = await ReturnedQuantities.OfAsync(db, original.Id, query.AdjustmentId, cancellationToken);
        return Result.Success<IReadOnlyList<ReturnableLineDto>>(lines.Select(l => new ReturnableLineDto(
            l.Id,
            l.LineNo,
            l.ItemId,
            l.ItemId is { } itemId ? codes.GetValueOrDefault(itemId) : null,
            l.ItemName,
            l.UnitName,
            l.Quantity!.Value,
            Math.Max(l.Quantity.Value - taken.GetValueOrDefault(l.Id), 0m),
            l.UnitPrice,
            l.Amount,
            l.VatKey,
            original.Type == VoucherType.PurchaseInvoice ? l.DebitAccountId : null,
            l.WarehouseId,
            l.WarehouseId is { } warehouseId ? warehouses.GetValueOrDefault(warehouseId) : null,
            l.Description)).ToList());
    }
}

/// <summary>Quantity already claimed from each line of an original invoice by its returns, drafts included.</summary>
internal static class ReturnedQuantities
{
    public static async Task<Dictionary<Guid, decimal>> OfAsync(
        IDatasetDbContext db, Guid originalId, Guid? exceptId, CancellationToken cancellationToken)
    {
        var rows = await (
            from voucher in db.Vouchers.AsNoTracking()
            join line in db.VoucherLines.AsNoTracking() on voucher.Id equals line.VoucherId
            where voucher.ParentVoucherId == originalId
                && (voucher.Type == VoucherType.PurchaseAdjustment || voucher.Type == VoucherType.SalesAdjustment)
                && voucher.Id != exceptId && line.SourceLineId != null
            select new { SourceLineId = line.SourceLineId!.Value, line.Quantity }).ToListAsync(cancellationToken);
        return rows.GroupBy(r => r.SourceLineId).ToDictionary(g => g.Key, g => g.Sum(r => r.Quantity ?? 0m));
    }
}

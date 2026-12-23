using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Catalogs;
using SlineBook.Domain.Common;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Inventory;

/// <summary>One line of a warehouse transfer voucher.</summary>
public sealed record StockTransferLineInput(
    Guid? ItemId,
    string? ItemName,
    string? UnitName,
    decimal? Quantity,
    string? Description = null);

/// <summary>Saves a draft "Phiếu chuyển kho" (ADR-075); new when <see cref="Id"/> is null.</summary>
public sealed record SaveStockTransferCommand(
    Guid? Id,
    string? Number,
    DateOnly VoucherDate,
    DateOnly PostingDate,
    Guid? FromWarehouseId,
    Guid? ToWarehouseId,
    string? Description,
    IReadOnlyList<StockTransferLineInput> Lines,
    uint RowVersion = 0);

public sealed class SaveStockTransferHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    ICurrentSession session,
    IClock clock,
    PostingAccountResolver resolver) : ICommandHandler<SaveStockTransferCommand, Result<SavedVoucher>>
{
    public async Task<Result<SavedVoucher>> HandleAsync(SaveStockTransferCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(command.Id is null ? PermissionCodes.VoucherCreate : PermissionCodes.VoucherUpdate) is { } forbidden)
        {
            return forbidden;
        }

        if (command.Lines.Count == 0)
        {
            return new Error("stock_voucher.no_lines", StockVoucherErrorTexts.NoLines);
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var lines = await BuildLinesAsync(db, command, cancellationToken);
            if (lines.IsFailure)
            {
                return lines.Error!;
            }

            var header = new VoucherHeader(command.VoucherDate, command.PostingDate, Description: command.Description);
            var save = new SaveVoucherCommand(command.Id, VoucherType.StockTransfer, command.Number, header, lines.Value, command.RowVersion);
            var staged = await SaveVoucherHandler.StageAsync(db, save, session.User?.UserName, clock.Now, cancellationToken);
            if (staged.IsFailure)
            {
                return staged.Error!;
            }

            var voucher = staged.Value;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success(new SavedVoucher(voucher.Id, voucher.Number, voucher.RowVersion));
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new Error("concurrency", AppMessages.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            return new Error("voucher.number_taken", VoucherTexts.NumberTaken);
        }
    }

    private async Task<Result<IReadOnlyList<VoucherLineInput>>> BuildLinesAsync(
        IDatasetDbContext db, SaveStockTransferCommand command, CancellationToken cancellationToken)
    {
        var warehouses = (await db.CatalogItems.AsNoTracking()
                .Where(c => c.CatalogType == "warehouses" && c.IsActive)
                .Select(c => c.Id)
                .ToListAsync(cancellationToken))
            .ToHashSet();
        if (command.FromWarehouseId is not { } from || !warehouses.Contains(from))
        {
            return Fail("stock_voucher.warehouse", StockVoucherErrorTexts.NeedSourceWarehouse);
        }

        if (command.ToWarehouseId is not { } to || !warehouses.Contains(to))
        {
            return Fail("stock_voucher.warehouse", StockVoucherErrorTexts.NeedTargetWarehouse);
        }

        if (from == to)
        {
            return Fail("stock_voucher.same_warehouse", StockVoucherErrorTexts.SameWarehouse);
        }

        var itemIds = command.Lines.Where(l => l.ItemId != null).Select(l => l.ItemId!.Value).Distinct().ToList();
        var items = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, cancellationToken);

        var result = new List<VoucherLineInput>();
        for (var i = 0; i < command.Lines.Count; i++)
        {
            var line = command.Lines[i];
            var no = i + 1;
            if (line.ItemId is not { } itemId || !items.TryGetValue(itemId, out var item))
            {
                return Fail("stock_voucher.item", StockVoucherErrorTexts.NeedItem, no);
            }

            if (item.Kind == ItemKind.Service)
            {
                return Fail("stock.service", StockTexts.ServiceNotStocked, no, item.Code);
            }

            if (line.Quantity is not > 0m)
            {
                return Fail("stock_voucher.quantity", StockVoucherErrorTexts.NeedQuantity, no);
            }

            var accounts = await StockPosting.TransferAccountsAsync(db, resolver, itemId, from, to, command.PostingDate, cancellationToken);
            if (accounts.IsFailure)
            {
                return accounts.Error!;
            }

            result.Add(new VoucherLineInput(
                accounts.Value.Target,
                accounts.Value.Source,
                0m,
                ItemId: itemId,
                Description: line.Description,
                Kind: VoucherLineKind.StockTransfer,
                ItemName: string.IsNullOrWhiteSpace(line.ItemName) ? item.Name : line.ItemName,
                Quantity: line.Quantity,
                UnitName: line.UnitName,
                WarehouseId: from,
                ToWarehouseId: to));
        }

        return Result.Success<IReadOnlyList<VoucherLineInput>>(result);

        static Error Fail(string code, string template, params object[] args) =>
            new(code, string.Format(CultureInfo.GetCultureInfo("vi-VN"), template, args));
    }
}

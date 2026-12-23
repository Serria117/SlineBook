using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Catalogs;
using SlineBook.Domain.Common;
using SlineBook.Domain.Vouchers;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Inventory;

/// <summary>One line of a stock receipt or issue voucher.</summary>
/// <param name="AccountId">The counterpart: credited on a receipt, debited on an issue.</param>
/// <param name="Amount">Value of the goods on a receipt; ignored on an issue, whose cost the stock costing gives.</param>
/// <param name="InventoryAccountId">
/// Inventory account of a receipt; null takes the account of the goods (<see cref="StockPosting.InventoryAccountAsync"/>),
/// as an issue always does.
/// </param>
public sealed record StockVoucherLineInput(
    Guid? ItemId,
    string? ItemName,
    string? UnitName,
    decimal? Quantity,
    Guid? WarehouseId,
    Guid? AccountId,
    decimal Amount = 0m,
    decimal? UnitPrice = null,
    Guid? InventoryAccountId = null,
    string? Description = null);

/// <summary>Saves a draft "Phiếu nhập kho khác" or "Phiếu xuất kho khác" (ADR-074); new when <see cref="Id"/> is null.</summary>
public sealed record SaveStockVoucherCommand(
    Guid? Id,
    VoucherType Type,
    string? Number,
    DateOnly VoucherDate,
    DateOnly PostingDate,
    Guid? PartnerId,
    string? Description,
    IReadOnlyList<StockVoucherLineInput> Lines,
    uint RowVersion = 0);

public sealed class SaveStockVoucherHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    ICurrentSession session,
    IClock clock,
    PostingAccountResolver resolver) : ICommandHandler<SaveStockVoucherCommand, Result<SavedVoucher>>
{
    public async Task<Result<SavedVoucher>> HandleAsync(SaveStockVoucherCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(command.Id is null ? PermissionCodes.VoucherCreate : PermissionCodes.VoucherUpdate) is { } forbidden)
        {
            return forbidden;
        }

        // A transfer has its own command (ADR-075).
        if (command.Type is not (VoucherType.StockReceipt or VoucherType.StockIssue))
        {
            return new Error("stock_voucher.type_invalid", StockVoucherErrorTexts.TypeInvalid);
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

            var header = new VoucherHeader(command.VoucherDate, command.PostingDate, PartnerId: command.PartnerId, Description: command.Description);
            var save = new SaveVoucherCommand(command.Id, command.Type, command.Number, header, lines.Value, command.RowVersion);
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
        IDatasetDbContext db, SaveStockVoucherCommand command, CancellationToken cancellationToken)
    {
        var receipt = command.Type == VoucherType.StockReceipt;
        var itemIds = command.Lines.Where(l => l.ItemId != null).Select(l => l.ItemId!.Value).Distinct().ToList();
        var items = await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, cancellationToken);
        var warehouses = (await db.CatalogItems.AsNoTracking()
                .Where(c => c.CatalogType == "warehouses" && c.IsActive)
                .Select(c => c.Id)
                .ToListAsync(cancellationToken))
            .ToHashSet();
        var accounts = await db.Accounts.AsNoTracking().ToListAsync(cancellationToken);
        var byId = accounts.ToDictionary(a => a.Id);
        var usable = accounts.Where(a => PostingRoleResolver.IsPostable(a, accounts)).Select(a => a.Id).ToHashSet();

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

            if (line.WarehouseId is not { } warehouseId || !warehouses.Contains(warehouseId))
            {
                return Fail("stock_voucher.warehouse", StockVoucherErrorTexts.NeedWarehouse, no);
            }

            if (line.Quantity is not > 0m)
            {
                return Fail("stock_voucher.quantity", StockVoucherErrorTexts.NeedQuantity, no);
            }

            var side = receipt ? StockVoucherErrorTexts.CounterAccount : StockVoucherErrorTexts.CostAccount;
            if (line.AccountId is not { } accountId || !byId.TryGetValue(accountId, out var account))
            {
                return Fail("stock_voucher.account", StockVoucherErrorTexts.NeedAccount, no, side);
            }

            if (!usable.Contains(accountId))
            {
                return Fail("stock_voucher.account_unusable", StockVoucherErrorTexts.AccountUnusable, no, account.Number);
            }

            // Goods on these accounts are on the stock card, which a plain entry would not move.
            if (StockAccounts.IsStockCardAccount(account.Number))
            {
                return Fail("stock_voucher.stock_account", StockVoucherErrorTexts.StockAccountAsCounterpart, no, side, account.Number);
            }

            if (receipt && line.Amount <= 0m)
            {
                return Fail("stock_voucher.amount", StockVoucherErrorTexts.NeedAmount, no);
            }

            Guid inventoryId;
            if (receipt && line.InventoryAccountId is { } chosen)
            {
                inventoryId = chosen;
            }
            else
            {
                var found = await StockPosting.InventoryAccountAsync(db, resolver, itemId, warehouseId, command.PostingDate, cancellationToken);
                if (found.IsFailure)
                {
                    return found.Error!;
                }

                inventoryId = found.Value;
            }

            if (receipt)
            {
                if (!byId.TryGetValue(inventoryId, out var inventory) || !StockAccounts.IsStockCardAccount(inventory.Number))
                {
                    return Fail("stock_voucher.inventory_account", StockVoucherErrorTexts.NeedInventoryAccount, no);
                }

                if (!usable.Contains(inventoryId))
                {
                    return Fail("stock_voucher.account_unusable", StockVoucherErrorTexts.AccountUnusable, no, inventory.Number);
                }
            }
            else if (inventoryId == accountId)
            {
                return Fail("stock.issue_account", StockTexts.IssueAccountIsInventory, no);
            }

            var partnerId = VoucherPostingChecker.IsDebtAccount(account.Number) ? command.PartnerId : null;
            result.Add(new VoucherLineInput(
                receipt ? inventoryId : accountId,
                receipt ? accountId : inventoryId,
                receipt ? line.Amount : 0m,
                partnerId,
                ItemId: itemId,
                Description: line.Description,
                Kind: receipt ? VoucherLineKind.Main : VoucherLineKind.StockIssue,
                ItemName: string.IsNullOrWhiteSpace(line.ItemName) ? item.Name : line.ItemName,
                Quantity: line.Quantity,
                UnitPrice: receipt ? line.UnitPrice : null,
                UnitName: line.UnitName,
                WarehouseId: warehouseId));
        }

        return Result.Success<IReadOnlyList<VoucherLineInput>>(result);

        static Error Fail(string code, string template, params object[] args) =>
            new(code, string.Format(CultureInfo.GetCultureInfo("vi-VN"), template, args));
    }
}

/// <summary>The inventory accounts that goods are kept on by warehouse.</summary>
public static class StockAccounts
{
    private static readonly string[] Prefixes = ["152", "153", "155", "156"];

    /// <summary>152, 153, 155, 156 and their detail accounts. 151, 154 and 157 are not kept by warehouse.</summary>
    public static bool IsStockCardAccount(string number) => Prefixes.Any(p => number.StartsWith(p, StringComparison.Ordinal));
}

using SlineBook.Application.Accounts;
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

namespace SlineBook.Application.Catalogs;

/// <summary>An item of the goods and materials catalog, with the name of its unit.</summary>
public sealed record ItemDto(
    Guid Id,
    string Code,
    string Name,
    ItemKind Kind,
    Guid? UnitId,
    string? UnitName,
    Guid? PurchaseAccountId,
    Guid? SalesAccountId,
    decimal? DefaultVatRate,
    string? Note,
    bool IsActive,
    uint RowVersion,
    DateTimeOffset CreatedAt,
    string? CreatedBy,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy)
{
    public static ItemDto From(Item i, string? unitName) =>
        new(i.Id, i.Code, i.Name, i.Kind, i.UnitId, unitName, i.PurchaseAccountId, i.SalesAccountId, i.DefaultVatRate, i.Note,
            i.IsActive, i.RowVersion, i.CreatedAt, i.CreatedBy, i.UpdatedAt, i.UpdatedBy);
}

public sealed record ListItemsQuery(string? Search = null, bool IncludeInactive = true, IReadOnlyList<ItemKind>? Kinds = null);

public sealed class ListItemsHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<ListItemsQuery, Result<IReadOnlyList<ItemDto>>>
{
    public async Task<Result<IReadOnlyList<ItemDto>>> HandleAsync(ListItemsQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.CatalogView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var items = db.Items.AsNoTracking().AsQueryable();
        if (!query.IncludeInactive)
        {
            items = items.Where(x => x.IsActive);
        }

        if (query.Kinds is { Count: > 0 } kinds)
        {
            items = items.Where(x => kinds.Contains(x.Kind));
        }

        foreach (var term in SearchText.Terms(query.Search))
        {
            var current = term;
            items = items.Where(x => x.SearchText.Contains(current));
        }

        var list = await items.OrderBy(x => x.Code).ToListAsync(cancellationToken);
        var unitIds = list.Where(x => x.UnitId != null).Select(x => x.UnitId!.Value).Distinct().ToList();
        var units = await db.CatalogItems.AsNoTracking().Where(u => unitIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, cancellationToken);
        return Result.Success<IReadOnlyList<ItemDto>>(list.Select(i => ItemDto.From(i, i.UnitId is { } id ? units.GetValueOrDefault(id) : null)).ToList());
    }
}

public sealed record GetItemQuery(Guid Id);

public sealed class GetItemHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<GetItemQuery, Result<ItemDto>>
{
    public async Task<Result<ItemDto>> HandleAsync(GetItemQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.CatalogView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var item = await db.Items.AsNoTracking().SingleOrDefaultAsync(x => x.Id == query.Id, cancellationToken);
        if (item is null)
        {
            return new Error("item.not_found", ItemTexts.NotFound);
        }

        var unitName = item.UnitId is { } unitId
            ? await db.CatalogItems.AsNoTracking().Where(u => u.Id == unitId).Select(u => u.Name).SingleOrDefaultAsync(cancellationToken)
            : null;
        return Result.Success(ItemDto.From(item, unitName));
    }
}

public sealed record SaveItemCommand(
    Guid? Id,
    string Code,
    string Name,
    ItemKind Kind,
    Guid? UnitId,
    Guid? PurchaseAccountId,
    Guid? SalesAccountId,
    decimal? DefaultVatRate,
    string? Note,
    bool IsActive = true,
    uint RowVersion = 0);

public sealed class SaveItemHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer, AccountRuleStore accountRules)
    : ICommandHandler<SaveItemCommand, Result<ItemDto>>
{
    public async Task<Result<ItemDto>> HandleAsync(SaveItemCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.CatalogManage) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var normalizedCode = Item.NormalizeCode(command.Code);
        if (normalizedCode.Length > 0 &&
            await db.Items.AnyAsync(x => x.CodeNormalized == normalizedCode && x.Id != command.Id, cancellationToken))
        {
            return new Error("item.code_taken", ItemTexts.CodeTaken);
        }

        var accountCheck = await CheckAccountsAsync(db, command, await accountRules.LoadAsync(cancellationToken), cancellationToken);
        if (accountCheck is not null)
        {
            return accountCheck;
        }

        try
        {
            Item item;
            if (command.Id is { } id)
            {
                var existing = await db.Items.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
                if (existing is null)
                {
                    return new Error("item.not_found", ItemTexts.NotFound);
                }

                db.Entry(existing).Property(x => x.RowVersion).OriginalValue = command.RowVersion;
                existing.Update(command.Code, command.Name, command.Kind, command.UnitId, command.PurchaseAccountId, command.SalesAccountId,
                    command.DefaultVatRate, command.Note, command.IsActive);
                item = existing;
            }
            else
            {
                item = Item.Create(command.Code, command.Name, command.Kind, command.UnitId, command.PurchaseAccountId, command.SalesAccountId,
                    command.DefaultVatRate, command.Note);
                db.Items.Add(item);
            }

            await db.SaveChangesAsync(cancellationToken);
            var unitName = item.UnitId is { } unitId
                ? await db.CatalogItems.AsNoTracking().Where(u => u.Id == unitId).Select(u => u.Name).SingleOrDefaultAsync(cancellationToken)
                : null;
            return Result.Success(ItemDto.From(item, unitName));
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
            return new Error("item.code_taken", ItemTexts.CodeTaken);
        }
    }

    /// <summary>Default accounts must be allowed on the vouchers the item is used on (same lists the voucher pickers use).</summary>
    private static async Task<Error?> CheckAccountsAsync(IDatasetDbContext db, SaveItemCommand command, AccountRules rules, CancellationToken cancellationToken)
    {
        var kind = command.Kind == ItemKind.Service ? TradeKind.Services : TradeKind.Goods;
        if (command.PurchaseAccountId is { } purchaseId)
        {
            var number = await db.Accounts.AsNoTracking().Where(a => a.Id == purchaseId).Select(a => a.Number).SingleOrDefaultAsync(cancellationToken);
            if (number is null || !rules.AllowsPurchase(number, kind, false))
            {
                return new Error("item.purchase_account_not_allowed", string.Format(System.Globalization.CultureInfo.CurrentCulture, ItemTexts.PurchaseAccountNotAllowed, number ?? "?"));
            }
        }

        if (command.SalesAccountId is { } salesId)
        {
            var number = await db.Accounts.AsNoTracking().Where(a => a.Id == salesId).Select(a => a.Number).SingleOrDefaultAsync(cancellationToken);
            if (number is null || !rules.AllowsSale(number, kind))
            {
                return new Error("item.sales_account_not_allowed", string.Format(System.Globalization.CultureInfo.CurrentCulture, ItemTexts.SalesAccountNotAllowed, number ?? "?"));
            }
        }

        return null;
    }
}

public sealed record DeleteItemCommand(Guid Id);

public sealed class DeleteItemHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<DeleteItemCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteItemCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.CatalogManage) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        var item = await db.Items.SingleOrDefaultAsync(x => x.Id == command.Id, cancellationToken);
        if (item is null)
        {
            return Result.Failure(new Error("item.not_found", ItemTexts.NotFound));
        }

        if (await db.VoucherLines.AnyAsync(l => l.ItemId == command.Id, cancellationToken)
            || await db.OpeningStocks.AnyAsync(s => s.ItemId == command.Id, cancellationToken))
        {
            return Result.Failure(new Error("item.in_use", ItemTexts.InUse));
        }

        db.Items.Remove(item);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>Default purchase and sales account for a new item of the given kind, from the regime's posting roles.</summary>
public sealed record SuggestItemAccountsQuery(ItemKind Kind);

public sealed record ItemAccountSuggestion(Guid? PurchaseAccountId, Guid? SalesAccountId);

public sealed class SuggestItemAccountsHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer, PostingAccountResolver resolver, IClock clock,
    AccountRuleStore accountRules)
    : IQueryHandler<SuggestItemAccountsQuery, Result<ItemAccountSuggestion>>
{
    public async Task<Result<ItemAccountSuggestion>> HandleAsync(SuggestItemAccountsQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.CatalogView) is { } forbidden)
        {
            return forbidden;
        }

        // Only roles the owner approved: services are bought on no default account, finished products are not bought.
        PostingRole? purchase = query.Kind switch
        {
            ItemKind.Goods => PostingRole.GoodsInventory,
            ItemKind.Material => PostingRole.MaterialInventory,
            ItemKind.Tool => PostingRole.ToolInventory,
            _ => null,
        };
        PostingRole? sales = query.Kind switch
        {
            ItemKind.Goods => PostingRole.RevenueGoods,
            ItemKind.FinishedProduct => PostingRole.RevenueProduct,
            ItemKind.Service => PostingRole.RevenueService,
            _ => null,
        };

        await using var db = dbFactory.Create();
        var kind = query.Kind == ItemKind.Service ? TradeKind.Services : TradeKind.Goods;
        var rules = await accountRules.LoadAsync(cancellationToken);
        var purchaseId = await TryResolveAsync(db, purchase, accountNumber => rules.AllowsPurchase(accountNumber, kind, false), cancellationToken);
        var salesId = await TryResolveAsync(db, sales, accountNumber => rules.AllowsSale(accountNumber, kind), cancellationToken);
        return Result.Success(new ItemAccountSuggestion(purchaseId, salesId));
    }

    private async Task<Guid?> TryResolveAsync(IDatasetDbContext db, PostingRole? role, Func<string, bool> allowed, CancellationToken cancellationToken)
    {
        if (role is null)
        {
            return null;
        }

        var resolved = await resolver.ResolveAsync(db, clock.Today, [role.Value], cancellationToken);
        if (resolved.IsFailure || !resolved.Value.TryGetValue(role.Value, out var id))
        {
            return null;
        }

        var number = await db.Accounts.AsNoTracking().Where(a => a.Id == id).Select(a => a.Number).SingleOrDefaultAsync(cancellationToken);
        return number is not null && allowed(number) ? id : null;
    }
}

internal static class ItemTexts
{
    public const string NotFound = "Không tìm thấy hàng hóa.";
    public const string CodeTaken = "Mã hàng đã tồn tại.";
    public const string InUse = "Hàng hóa đã được dùng trên chứng từ, không xóa được. Bỏ chọn \"Đang dùng\" để ngừng sử dụng.";
    public const string PurchaseAccountNotAllowed = "TK mua {0} không dùng được cho loại hàng này.";
    public const string SalesAccountNotAllowed = "TK bán {0} không dùng được cho loại hàng này.";
}

using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Catalogs;
using SlineBook.Domain.Common;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Catalogs;

/// <summary>A generic catalog item displayed in <c>GenericCatalogPage</c>.</summary>
public sealed record CatalogItemDto(
    Guid Id,
    string CatalogType,
    string Code,
    string Name,
    string? Description,
    bool IsActive,
    uint RowVersion,
    DateTimeOffset CreatedAt,
    string? CreatedBy,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy)
{
    public static CatalogItemDto From(CatalogItem item) =>
        new(
            item.Id,
            item.CatalogType,
            item.Code,
            item.Name,
            item.Description,
            item.IsActive,
            item.RowVersion,
            item.CreatedAt,
            item.CreatedBy,
            item.UpdatedAt,
            item.UpdatedBy);
}

public sealed record ListCatalogItemsQuery(string CatalogType, string? Search = null, bool IncludeInactive = true);

public sealed class ListCatalogItemsHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<ListCatalogItemsQuery, Result<IReadOnlyList<CatalogItemDto>>>
{
    public async Task<Result<IReadOnlyList<CatalogItemDto>>> HandleAsync(ListCatalogItemsQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.CatalogView) is { } forbidden)
        {
            return forbidden;
        }

        var type = (query.CatalogType ?? string.Empty).Trim();
        await using var db = dbFactory.Create();
        var itemsQuery = db.CatalogItems.AsNoTracking()
            .Where(x => x.CatalogType == type);

        if (!query.IncludeInactive)
        {
            itemsQuery = itemsQuery.Where(x => x.IsActive);
        }

        var terms = SearchText.Terms(query.Search);
        foreach (var term in terms)
        {
            var current = term;
            itemsQuery = itemsQuery.Where(x => x.SearchText.Contains(current));
        }

        var items = await itemsQuery
            .OrderBy(x => x.Code)
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<CatalogItemDto>>(items.Select(CatalogItemDto.From).ToList());
    }
}

public sealed record CreateCatalogItemCommand(string CatalogType, string Code, string Name, string? Description);

public sealed class CreateCatalogItemHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<CreateCatalogItemCommand, Result<CatalogItemDto>>
{
    public async Task<Result<CatalogItemDto>> HandleAsync(CreateCatalogItemCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.CatalogManage) is { } forbidden)
        {
            return forbidden;
        }

        var type = (command.CatalogType ?? string.Empty).Trim();
        var normalizedCode = CatalogItem.NormalizeCode(command.Code);

        await using var db = dbFactory.Create();
        if (!string.IsNullOrEmpty(normalizedCode) &&
            await db.CatalogItems.AnyAsync(x => x.CatalogType == type && x.CodeNormalized == normalizedCode, cancellationToken))
        {
            return new Error("catalog.code_taken", AppMessages.CatalogItemCodeTaken);
        }

        try
        {
            var item = CatalogItem.Create(type, command.Code, command.Name, command.Description);
            db.CatalogItems.Add(item);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(CatalogItemDto.From(item));
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            return new Error("catalog.code_taken", AppMessages.CatalogItemCodeTaken);
        }
    }
}

public sealed record UpdateCatalogItemCommand(Guid Id, string Code, string Name, string? Description, bool IsActive, uint RowVersion);

public sealed class UpdateCatalogItemHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<UpdateCatalogItemCommand, Result<CatalogItemDto>>
{
    public async Task<Result<CatalogItemDto>> HandleAsync(UpdateCatalogItemCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.CatalogManage) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var item = await db.CatalogItems.SingleOrDefaultAsync(x => x.Id == command.Id, cancellationToken);
        if (item is null)
        {
            return new Error("catalog.not_found", AppMessages.CatalogItemNotFound);
        }

        var normalizedCode = CatalogItem.NormalizeCode(command.Code);
        if (!string.IsNullOrEmpty(normalizedCode) &&
            await db.CatalogItems.AnyAsync(x => x.CatalogType == item.CatalogType && x.CodeNormalized == normalizedCode && x.Id != item.Id, cancellationToken))
        {
            return new Error("catalog.code_taken", AppMessages.CatalogItemCodeTaken);
        }

        db.Entry(item).Property(x => x.RowVersion).OriginalValue = command.RowVersion;
        try
        {
            item.Update(command.Code, command.Name, command.Description, command.IsActive);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(CatalogItemDto.From(item));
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
            return new Error("catalog.code_taken", AppMessages.CatalogItemCodeTaken);
        }
    }
}

public sealed record DeleteCatalogItemCommand(Guid Id);

public sealed class DeleteCatalogItemHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<DeleteCatalogItemCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteCatalogItemCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.CatalogManage) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        var item = await db.CatalogItems.SingleOrDefaultAsync(x => x.Id == command.Id, cancellationToken);
        if (item is null)
        {
            return Result.Failure(new Error("catalog.not_found", AppMessages.CatalogItemNotFound));
        }

        if (item.CatalogType == "warehouses"
            && (await db.VoucherLines.AnyAsync(l => l.WarehouseId == item.Id || l.ToWarehouseId == item.Id, cancellationToken)
                || await db.OpeningStocks.AnyAsync(s => s.WarehouseId == item.Id, cancellationToken)))
        {
            return Result.Failure(new Error("catalog.in_use", AppMessages.WarehouseInUse));
        }

        db.CatalogItems.Remove(item);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

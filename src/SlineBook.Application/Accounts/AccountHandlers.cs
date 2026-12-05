using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Common;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Accounts;

/// <summary>An account as shown in "Hệ thống tài khoản".</summary>
public sealed record AccountDto(
    Guid Id,
    string Number,
    string Name,
    int Level,
    Guid? ParentId,
    BalanceNature BalanceNature,
    AccountCategory Category,
    AccountOrigin Origin,
    bool IsActive,
    uint RowVersion)
{
    public static AccountDto From(Account a) =>
        new(a.Id, a.Number, a.Name, a.Level, a.ParentId, a.BalanceNature, a.Category, a.Origin, a.IsActive, a.RowVersion);
}

public sealed record ListAccountsQuery(bool IncludeInactive = true);

public sealed class ListAccountsHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<ListAccountsQuery, Result<IReadOnlyList<AccountDto>>>
{
    public async Task<Result<IReadOnlyList<AccountDto>>> HandleAsync(ListAccountsQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.AccountView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var accounts = await db.Accounts.AsNoTracking()
            .Where(a => query.IncludeInactive || a.IsActive)
            .OrderBy(a => a.Number)
            .ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<AccountDto>>(accounts.Select(AccountDto.From).ToList());
    }
}

/// <summary>Adds a detail account ("tài khoản chi tiết") of the business under an existing account.</summary>
public sealed record CreateDetailAccountCommand(Guid ParentId, string Number, string Name, BalanceNature? BalanceNature = null);

public sealed class CreateDetailAccountHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<CreateDetailAccountCommand, Result<AccountDto>>
{
    public async Task<Result<AccountDto>> HandleAsync(CreateDetailAccountCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.AccountManage) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var parent = await db.Accounts.SingleOrDefaultAsync(a => a.Id == command.ParentId, cancellationToken);
        if (parent is null)
        {
            return new Error("account.not_found", AppMessages.AccountNotFound);
        }

        var number = (command.Number ?? string.Empty).Trim();
        if (await db.Accounts.AnyAsync(a => a.Number == number, cancellationToken))
        {
            return new Error("account.number_taken", AppMessages.AccountNumberTaken);
        }

        try
        {
            var account = Account.CreateDetail(parent, number, command.Name, command.BalanceNature);
            db.Accounts.Add(account);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(AccountDto.From(account));
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            return new Error("account.number_taken", AppMessages.AccountNumberTaken);
        }
    }
}

public sealed record RenameAccountCommand(Guid Id, string Name, uint RowVersion);

public sealed class RenameAccountHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<RenameAccountCommand, Result<AccountDto>>
{
    public async Task<Result<AccountDto>> HandleAsync(RenameAccountCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.AccountManage) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var account = await db.Accounts.SingleOrDefaultAsync(a => a.Id == command.Id, cancellationToken);
        if (account is null)
        {
            return new Error("account.not_found", AppMessages.AccountNotFound);
        }

        db.Entry(account).Property(a => a.RowVersion).OriginalValue = command.RowVersion;
        try
        {
            account.Rename(command.Name);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(AccountDto.From(account));
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new Error("concurrency", AppMessages.ConcurrencyConflict);
        }
    }
}

/// <summary>Ngừng sử dụng / sử dụng lại một tài khoản. Accounts are never deleted (they may carry history).</summary>
public sealed record SetAccountActiveCommand(Guid Id, bool IsActive, uint RowVersion);

public sealed class SetAccountActiveHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<SetAccountActiveCommand, Result<AccountDto>>
{
    public async Task<Result<AccountDto>> HandleAsync(SetAccountActiveCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.AccountManage) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var account = await db.Accounts.SingleOrDefaultAsync(a => a.Id == command.Id, cancellationToken);
        if (account is null)
        {
            return new Error("account.not_found", AppMessages.AccountNotFound);
        }

        if (command.IsActive)
        {
            if (account.ParentId is { } parentId && !await db.Accounts.AnyAsync(a => a.Id == parentId && a.IsActive, cancellationToken))
            {
                return new Error("account.parent_inactive", "Tài khoản cha đang ngừng sử dụng; hãy sử dụng lại tài khoản cha trước.");
            }

            account.Activate();
        }
        else
        {
            if (await db.Accounts.AnyAsync(a => a.ParentId == account.Id && a.IsActive, cancellationToken))
            {
                return new Error("account.active_children", AppMessages.AccountHasActiveChildren);
            }

            account.Deactivate();
        }

        db.Entry(account).Property(a => a.RowVersion).OriginalValue = command.RowVersion;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(AccountDto.From(account));
        }
        catch (DbUpdateConcurrencyException)
        {
            return new Error("concurrency", AppMessages.ConcurrencyConflict);
        }
    }
}

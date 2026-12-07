using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Banking;
using SlineBook.Domain.Common;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Banking;

public static class BankAccountTexts
{
    public const string NotFound = "Không tìm thấy tài khoản ngân hàng.";
    public const string CodeTaken = "Mã tài khoản ngân hàng đã được dùng.";
    public const string GlRequired = "Chọn tài khoản kế toán gắn với tài khoản ngân hàng.";
    public const string GlNotFound = "Không tìm thấy tài khoản kế toán đã chọn.";
    public const string GlNotDeposit = "Tài khoản kế toán phải thuộc nhóm tiền gửi ngân hàng (112 và các tài khoản con).";
    public const string GlInactive = "Tài khoản kế toán đã ngừng sử dụng.";
    public const string GlNotLeaf = "Tài khoản kế toán còn tài khoản chi tiết. Chọn tài khoản chi tiết hoặc tạo tài khoản con mới.";
    public const string GlTaken = "Tài khoản kế toán này đã gắn với tài khoản ngân hàng {0}.";
    public const string GlLocked = "Tài khoản ngân hàng đã có phát sinh, không đổi được tài khoản kế toán.";
    public const string ParentHasEntries = "Tài khoản {0} đã có phát sinh hoặc số dư đầu kỳ nên không thêm được tài khoản con.";
    public const string ParentBound = "Tài khoản {0} đang gắn với tài khoản ngân hàng {1} nên không thêm được tài khoản con.";
    public const string ChildNumberTaken = "Số hiệu tài khoản {0} đã tồn tại.";
    public const string ChildNumberFull = "Không còn số hiệu trống để tạo tài khoản con.";
}

public sealed record BankAccountDto(
    Guid Id,
    string Code,
    string AccountNumber,
    string? AccountHolder,
    string? BankCode,
    string? BankName,
    string? Branch,
    Guid GlAccountId,
    string GlAccountNumber,
    string GlAccountName,
    bool IsActive,
    uint RowVersion);

public sealed record ListBankAccountsQuery(string? Search = null, bool IncludeInactive = true);

public sealed class ListBankAccountsHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<ListBankAccountsQuery, Result<IReadOnlyList<BankAccountDto>>>
{
    public async Task<Result<IReadOnlyList<BankAccountDto>>> HandleAsync(ListBankAccountsQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.BankAccountView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var banks = db.BankAccounts.AsNoTracking().AsQueryable();
        if (!query.IncludeInactive)
        {
            banks = banks.Where(b => b.IsActive);
        }

        foreach (var term in SearchText.Terms(query.Search))
        {
            var current = term;
            banks = banks.Where(b => b.SearchText.Contains(current));
        }

        var rows = await banks.OrderBy(b => b.Code).ToListAsync(cancellationToken);
        var glIds = rows.Select(b => b.GlAccountId).Distinct().ToList();
        var accounts = await db.Accounts.AsNoTracking().Where(a => glIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, cancellationToken);
        IReadOnlyList<BankAccountDto> items = rows.Select(b =>
        {
            accounts.TryGetValue(b.GlAccountId, out var gl);
            return new BankAccountDto(b.Id, b.Code, b.AccountNumber, b.AccountHolder, b.BankCode, b.BankName, b.Branch,
                b.GlAccountId, gl?.Number ?? string.Empty, gl?.Name ?? string.Empty, b.IsActive, b.RowVersion);
        }).ToList();
        return Result.Success(items);
    }
}

public sealed record GlOption(Guid Id, string Number, string Name);

public sealed record DepositGlOption(Guid Id, string Number, string Name, bool IsParent, bool IsBoundToOther, bool IsBound, bool HasEntries);

/// <param name="Leaves">Deposit leaf accounts the bank account can be linked to (free, or the one it already uses).</param>
/// <param name="Parents">Deposit accounts a new detail account can be created under (no entries, not linked).</param>
public sealed record BankGlOptions(IReadOnlyList<GlOption> Leaves, IReadOnlyList<GlOption> Parents, IReadOnlyList<DepositGlOption>? AllDeposits = null);

/// <summary>Options of the "tài khoản kế toán" combobox of the bank account form. <see cref="EditingId"/> keeps its own account selectable.</summary>
public sealed record GetBankGlOptionsQuery(Guid? EditingId = null);

public sealed class GetBankGlOptionsHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<GetBankGlOptionsQuery, Result<BankGlOptions>>
{
    public async Task<Result<BankGlOptions>> HandleAsync(GetBankGlOptionsQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.BankAccountView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var deposits = (await db.Accounts.AsNoTracking().Where(a => a.IsActive && a.Number.StartsWith(BankAccountRules.DepositPrefix)).ToListAsync(cancellationToken))
            .OrderBy(a => a.Number, StringComparer.Ordinal)
            .ToList();
        var parentIds = deposits.Where(a => a.ParentId is not null).Select(a => a.ParentId!.Value).ToHashSet();
        var bound = await db.BankAccounts.AsNoTracking().ToDictionaryAsync(b => b.GlAccountId, b => b.Id, cancellationToken);
        var withEntries = (await db.LedgerEntries.AsNoTracking()
            .Where(e => deposits.Select(a => a.Id).Contains(e.AccountId))
            .Select(e => e.AccountId).Distinct().ToListAsync(cancellationToken)).ToHashSet();

        bool Free(Guid accountId) => !bound.TryGetValue(accountId, out var owner) || owner == query.EditingId;
        var leaves = deposits.Where(a => !parentIds.Contains(a.Id) && Free(a.Id)).Select(a => new GlOption(a.Id, a.Number, a.Name)).ToList();
        var parents = deposits.Where(a => !bound.ContainsKey(a.Id) && !withEntries.Contains(a.Id)).Select(a => new GlOption(a.Id, a.Number, a.Name)).ToList();
        var allDeposits = deposits.Select(a => new DepositGlOption(
            a.Id,
            a.Number,
            a.Name,
            parentIds.Contains(a.Id),
            !Free(a.Id),
            bound.ContainsKey(a.Id),
            withEntries.Contains(a.Id))).ToList();
        return Result.Success(new BankGlOptions(leaves, parents, allDeposits));
    }
}

/// <summary>
/// Creates or updates an own bank account. Link it to an existing leaf account with <see cref="GlAccountId"/>, or
/// give <see cref="NewDetailUnderAccountId"/> to create a detail account below that account and link to it
/// (<see cref="NewDetailNumber"/> and <see cref="NewDetailName"/> are optional).
/// </summary>
public sealed record SaveBankAccountCommand(
    Guid? Id,
    string Code,
    BankAccountInfo Info,
    Guid? GlAccountId,
    Guid? NewDetailUnderAccountId = null,
    string? NewDetailNumber = null,
    string? NewDetailName = null,
    uint RowVersion = 0);

public sealed record SavedBankAccount(Guid Id, Guid GlAccountId, uint RowVersion);

public sealed class SaveBankAccountHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<SaveBankAccountCommand, Result<SavedBankAccount>>
{
    public async Task<Result<SavedBankAccount>> HandleAsync(SaveBankAccountCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.BankAccountManage) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            BankAccount? bank = null;
            if (command.Id is { } id)
            {
                bank = await db.BankAccounts.SingleOrDefaultAsync(b => b.Id == id, cancellationToken);
                if (bank is null)
                {
                    return new Error("bank_account.not_found", BankAccountTexts.NotFound);
                }

                db.Entry(bank).Property(b => b.RowVersion).OriginalValue = command.RowVersion;
            }

            var normalized = (command.Code ?? string.Empty).Trim().ToUpperInvariant();
            if (normalized.Length > 0 && await db.BankAccounts.AnyAsync(b => b.CodeNormalized == normalized && b.Id != command.Id, cancellationToken))
            {
                return new Error("bank_account.code_taken", BankAccountTexts.CodeTaken);
            }

            var gl = await ResolveGlAccountAsync(db, command, bank, cancellationToken);
            if (gl.IsFailure)
            {
                return gl.Error!;
            }

            if (bank is null)
            {
                bank = BankAccount.Create(command.Code ?? string.Empty, gl.Value.Id, command.Info);
                db.BankAccounts.Add(bank);
            }
            else
            {
                bank.SetCode(command.Code ?? string.Empty);
                bank.Update(command.Info);
                if (bank.GlAccountId != gl.Value.Id)
                {
                    bank.SetGlAccount(gl.Value.Id);
                }

                db.Entry(bank).State = EntityState.Modified;
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success(new SavedBankAccount(bank.Id, bank.GlAccountId, bank.RowVersion));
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
            return new Error("bank_account.code_taken", BankAccountTexts.CodeTaken);
        }
    }

    private static async Task<Result<Account>> ResolveGlAccountAsync(IDatasetDbContext db, SaveBankAccountCommand command, BankAccount? existing, CancellationToken cancellationToken)
    {
        if (command.NewDetailUnderAccountId is { } parentId)
        {
            return await CreateDetailAsync(db, command, parentId, existing, cancellationToken);
        }

        if (command.GlAccountId is not { } glId)
        {
            return new Error("bank_account.gl_required", BankAccountTexts.GlRequired);
        }

        var account = await db.Accounts.SingleOrDefaultAsync(a => a.Id == glId, cancellationToken);
        if (account is null)
        {
            return new Error("bank_account.gl_not_found", BankAccountTexts.GlNotFound);
        }

        if (!BankAccountRules.IsDepositNumber(account.Number))
        {
            return new Error("bank_account.gl_not_deposit", BankAccountTexts.GlNotDeposit);
        }

        if (!account.IsActive)
        {
            return new Error("bank_account.gl_inactive", BankAccountTexts.GlInactive);
        }

        if (await db.Accounts.AnyAsync(a => a.ParentId == account.Id && a.IsActive, cancellationToken))
        {
            return new Error("bank_account.gl_not_leaf", BankAccountTexts.GlNotLeaf);
        }

        var owner = await db.BankAccounts.AsNoTracking().Where(b => b.GlAccountId == account.Id && b.Id != command.Id).Select(b => b.Code).FirstOrDefaultAsync(cancellationToken);
        if (owner is not null)
        {
            return new Error("bank_account.gl_taken", string.Format(System.Globalization.CultureInfo.CurrentCulture, BankAccountTexts.GlTaken, owner));
        }

        if (existing is not null && existing.GlAccountId != account.Id
            && await db.LedgerEntries.AnyAsync(e => e.BankAccountId == existing.Id, cancellationToken))
        {
            return new Error("bank_account.gl_locked", BankAccountTexts.GlLocked);
        }

        return Result.Success(account);
    }

    private static async Task<Result<Account>> CreateDetailAsync(IDatasetDbContext db, SaveBankAccountCommand command, Guid parentId, BankAccount? existing, CancellationToken cancellationToken)
    {
        var parent = await db.Accounts.SingleOrDefaultAsync(a => a.Id == parentId, cancellationToken);
        if (parent is null)
        {
            return new Error("bank_account.gl_not_found", BankAccountTexts.GlNotFound);
        }

        if (!BankAccountRules.IsDepositNumber(parent.Number))
        {
            return new Error("bank_account.gl_not_deposit", BankAccountTexts.GlNotDeposit);
        }

        if (!parent.IsActive)
        {
            return new Error("bank_account.gl_inactive", BankAccountTexts.GlInactive);
        }

        if (await db.LedgerEntries.AnyAsync(e => e.AccountId == parent.Id, cancellationToken))
        {
            return new Error("bank_account.parent_has_entries", string.Format(System.Globalization.CultureInfo.CurrentCulture, BankAccountTexts.ParentHasEntries, parent.Number));
        }

        var boundCode = await db.BankAccounts.AsNoTracking().Where(b => b.GlAccountId == parent.Id && b.Id != (existing == null ? Guid.Empty : existing.Id)).Select(b => b.Code).FirstOrDefaultAsync(cancellationToken);
        if (boundCode is not null)
        {
            return new Error("bank_account.parent_bound", string.Format(System.Globalization.CultureInfo.CurrentCulture, BankAccountTexts.ParentBound, parent.Number, boundCode));
        }

        var number = (command.NewDetailNumber ?? string.Empty).Trim();
        if (number.Length == 0)
        {
            var siblings = await db.Accounts.AsNoTracking().Where(a => a.Number.StartsWith(parent.Number)).Select(a => a.Number).ToListAsync(cancellationToken);
            number = BankAccountRules.NextChildNumber(parent.Number, siblings) ?? string.Empty;
            if (number.Length == 0)
            {
                return new Error("bank_account.child_number_full", BankAccountTexts.ChildNumberFull);
            }
        }
        else if (await db.Accounts.AnyAsync(a => a.Number == number, cancellationToken))
        {
            return new Error("bank_account.child_number_taken", string.Format(System.Globalization.CultureInfo.CurrentCulture, BankAccountTexts.ChildNumberTaken, number));
        }

        var name = string.IsNullOrWhiteSpace(command.NewDetailName) ? BankAccountRules.DefaultChildName(command.Info) : command.NewDetailName;
        var child = Account.CreateDetail(parent, number, name);
        db.Accounts.Add(child);
        return Result.Success(child);
    }
}

public sealed record SetBankAccountActiveCommand(Guid Id, bool IsActive, uint RowVersion = 0);

public sealed class SetBankAccountActiveHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<SetBankAccountActiveCommand, Result>
{
    public async Task<Result> HandleAsync(SetBankAccountActiveCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.BankAccountManage) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        var bank = await db.BankAccounts.SingleOrDefaultAsync(b => b.Id == command.Id, cancellationToken);
        if (bank is null)
        {
            return Result.Failure(new Error("bank_account.not_found", BankAccountTexts.NotFound));
        }

        db.Entry(bank).Property(b => b.RowVersion).OriginalValue = command.RowVersion;
        if (command.IsActive)
        {
            bank.Activate();
        }
        else
        {
            bank.Deactivate();
        }

        db.Entry(bank).State = EntityState.Modified;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(new Error("concurrency", AppMessages.ConcurrencyConflict));
        }

        return Result.Success();
    }
}

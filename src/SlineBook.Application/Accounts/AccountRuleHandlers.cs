using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Master;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Application.Accounts;

/// <summary>
/// Reads the allowed-account lists from the master database (ADR-066): one setting per edited list, shared by every
/// company and dataset. A list without a setting keeps its default.
/// </summary>
public sealed class AccountRuleStore(IMasterDbContextFactory masterFactory)
{
    private const string KeyPrefix = "account_rule.";

    internal static string Key(AccountRuleKind kind) => KeyPrefix + kind;

    public async Task<AccountRules> LoadAsync(CancellationToken cancellationToken = default)
    {
        await using var master = masterFactory.Create();
        var settings = await master.SystemSettings.AsNoTracking()
            .Where(s => s.Key.StartsWith(KeyPrefix))
            .ToListAsync(cancellationToken);

        var custom = new Dictionary<AccountRuleKind, IReadOnlyList<string>>();
        foreach (var setting in settings)
        {
            var prefixes = setting.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (Enum.TryParse<AccountRuleKind>(setting.Key[KeyPrefix.Length..], out var kind) && prefixes.Length > 0)
            {
                custom[kind] = prefixes;
            }
        }

        return new AccountRules(custom);
    }
}

public sealed record GetAccountRulesQuery;

public sealed class GetAccountRulesHandler(AccountRuleStore store, Authorizer authorizer)
    : IQueryHandler<GetAccountRulesQuery, Result<AccountRules>>
{
    public async Task<Result<AccountRules>> HandleAsync(GetAccountRulesQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.RequireSignedIn() is { } notSignedIn)
        {
            return notSignedIn;
        }

        return Result.Success(await store.LoadAsync(cancellationToken));
    }
}

/// <summary>Saves one list; null <see cref="Prefixes"/> restores its default.</summary>
public sealed record SaveAccountRuleCommand(AccountRuleKind Kind, IReadOnlyList<string>? Prefixes);

public sealed class SaveAccountRuleHandler(IMasterDbContextFactory masterFactory, Authorizer authorizer)
    : ICommandHandler<SaveAccountRuleCommand, Result>
{
    public async Task<Result> HandleAsync(SaveAccountRuleCommand command, CancellationToken cancellationToken = default)
    {
        // The lists apply to every company, so a role inside one dataset is not enough.
        if (authorizer.RequireSystemAdmin() is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        var prefixes = command.Prefixes?.Select(p => p.Trim()).Distinct().Order(StringComparer.Ordinal).ToList();
        if (prefixes is not null)
        {
            if (prefixes.Count == 0)
            {
                return Result.Failure(new Error("account_rule.empty", AccountRuleTexts.Empty));
            }

            if (prefixes.Find(p => !AccountRules.IsValidPrefix(p)) is { } invalid)
            {
                return Result.Failure(new Error("account_rule.prefix_invalid", string.Format(CultureInfo.InvariantCulture, AccountRuleTexts.PrefixInvalid, invalid)));
            }

            if (prefixes.SequenceEqual(AccountRules.DefaultPrefixes(command.Kind).Order(StringComparer.Ordinal)))
            {
                prefixes = null;
            }
        }

        await using var master = masterFactory.Create();
        var key = AccountRuleStore.Key(command.Kind);
        var setting = await master.SystemSettings.SingleOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (prefixes is null)
        {
            if (setting is not null)
            {
                master.SystemSettings.Remove(setting);
            }
        }
        else if (setting is null)
        {
            master.SystemSettings.Add(new SystemSetting { Key = key, Value = string.Join(',', prefixes) });
        }
        else
        {
            setting.Value = string.Join(',', prefixes);
        }

        await master.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public static class AccountRuleTexts
{
    public const string Empty = "Danh sách phải còn ít nhất một đầu số tài khoản.";
    public const string PrefixInvalid = "Đầu số \"{0}\" không hợp lệ: chỉ gồm chữ số, dài từ 3 đến 10.";
}

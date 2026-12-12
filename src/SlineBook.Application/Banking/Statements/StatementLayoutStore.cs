using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Master;

namespace SlineBook.Application.Banking.Statements;

/// <summary>
/// Layouts the user mapped by hand, one setting each in the master database, shared by every company (ADR-067).
/// </summary>
public sealed class StatementLayoutStore(IMasterDbContextFactory masterFactory)
{
    public const int NameMaxLength = 80;

    private const string KeyPrefix = "statement_layout.";

    private sealed record Saved(string Name, Dictionary<string, string> Columns);

    /// <summary>Built-in layouts first, then the user's.</summary>
    public async Task<IReadOnlyList<StatementLayout>> LoadAsync(CancellationToken cancellationToken = default) =>
        [.. BuiltInStatementLayouts.All, .. await LoadCustomAsync(cancellationToken)];

    public async Task<IReadOnlyList<StatementLayout>> LoadCustomAsync(CancellationToken cancellationToken = default)
    {
        await using var master = masterFactory.Create();
        var settings = await master.SystemSettings.AsNoTracking()
            .Where(s => s.Key.StartsWith(KeyPrefix))
            .ToListAsync(cancellationToken);
        return settings
            .Select(s => ToLayout(s.Key[KeyPrefix.Length..], s.Value))
            .OfType<StatementLayout>()
            .OrderBy(l => l.Name, StringComparer.CurrentCulture)
            .ToList();
    }

    /// <summary>Saves the layout; one with the same name is replaced. Returns its code.</summary>
    public async Task<string> SaveAsync(string name, IReadOnlyDictionary<StatementField, string> columns, CancellationToken cancellationToken = default)
    {
        var existing = (await LoadCustomAsync(cancellationToken)).FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
        var id = existing is null ? Guid.CreateVersion7().ToString("N") : existing.Code[StatementLayout.CustomPrefix.Length..];
        var value = JsonSerializer.Serialize(new Saved(name, columns.ToDictionary(c => c.Key.ToString(), c => c.Value)));

        await using var master = masterFactory.Create();
        var key = KeyPrefix + id;
        var setting = await master.SystemSettings.SingleOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (setting is null)
        {
            master.SystemSettings.Add(new SystemSetting { Key = key, Value = value });
        }
        else
        {
            setting.Value = value;
        }

        await master.SaveChangesAsync(cancellationToken);
        return StatementLayout.CustomPrefix + id;
    }

    public async Task DeleteAsync(string code, CancellationToken cancellationToken = default)
    {
        if (!code.StartsWith(StatementLayout.CustomPrefix, StringComparison.Ordinal))
        {
            return;
        }

        await using var master = masterFactory.Create();
        var key = KeyPrefix + code[StatementLayout.CustomPrefix.Length..];
        if (await master.SystemSettings.SingleOrDefaultAsync(s => s.Key == key, cancellationToken) is { } setting)
        {
            master.SystemSettings.Remove(setting);
            await master.SaveChangesAsync(cancellationToken);
        }
    }

    private static StatementLayout? ToLayout(string id, string value)
    {
        try
        {
            if (JsonSerializer.Deserialize<Saved>(value) is not { Name: { Length: > 0 } name, Columns: { } saved })
            {
                return null;
            }

            var columns = new Dictionary<StatementField, string>();
            foreach (var (field, title) in saved)
            {
                if (Enum.TryParse<StatementField>(field, out var parsed))
                {
                    columns[parsed] = title;
                }
            }

            return new StatementLayout(StatementLayout.CustomPrefix + id, name, columns, [], ExactTitles: true);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public sealed record ListStatementLayoutsQuery;

public sealed class ListStatementLayoutsHandler(StatementLayoutStore store, Authorizer authorizer)
    : IQueryHandler<ListStatementLayoutsQuery, Result<IReadOnlyList<StatementLayout>>>
{
    public async Task<Result<IReadOnlyList<StatementLayout>>> HandleAsync(ListStatementLayoutsQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.RequireSignedIn() is { } notSignedIn)
        {
            return notSignedIn;
        }

        return Result.Success(await store.LoadCustomAsync(cancellationToken));
    }
}

/// <summary>Saves a hand-mapped layout; <see cref="Columns"/> holds the column titles as printed in the file.</summary>
public sealed record SaveStatementLayoutCommand(string Name, IReadOnlyDictionary<StatementField, string> Columns);

public sealed class SaveStatementLayoutHandler(StatementLayoutStore store, Authorizer authorizer)
    : ICommandHandler<SaveStatementLayoutCommand, Result<string>>
{
    public async Task<Result<string>> HandleAsync(SaveStatementLayoutCommand command, CancellationToken cancellationToken = default)
    {
        // Layouts apply to every company, like the account lists (ADR-066).
        if (authorizer.RequireSystemAdmin() is { } forbidden)
        {
            return forbidden;
        }

        var name = (command.Name ?? string.Empty).Trim();
        if (name.Length is 0 or > StatementLayoutStore.NameMaxLength)
        {
            return new Error("bank_statement.layout_name", StatementTexts.LayoutNameRequired);
        }

        var columns = command.Columns.Where(c => !string.IsNullOrWhiteSpace(c.Value)).ToDictionary(c => c.Key, c => c.Value.Trim());
        if (!(columns.ContainsKey(StatementField.TransactionTime) || columns.ContainsKey(StatementField.PostingDate))
            || !(columns.ContainsKey(StatementField.Debit) || columns.ContainsKey(StatementField.Credit))
            || !columns.ContainsKey(StatementField.Description))
        {
            return new Error("bank_statement.layout_columns", StatementTexts.LayoutColumnsRequired);
        }

        return Result.Success(await store.SaveAsync(name, columns, cancellationToken));
    }
}

public sealed record DeleteStatementLayoutCommand(string Code);

public sealed class DeleteStatementLayoutHandler(StatementLayoutStore store, Authorizer authorizer)
    : ICommandHandler<DeleteStatementLayoutCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteStatementLayoutCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.RequireSystemAdmin() is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await store.DeleteAsync(command.Code, cancellationToken);
        return Result.Success();
    }
}

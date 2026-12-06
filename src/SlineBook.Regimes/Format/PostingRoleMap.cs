using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Regimes.Format;

/// <summary>
/// Default account number of each <see cref="PostingRole"/> per regime (ADR-037). The file is reviewed and approved
/// by the owner and edited by hand (unlike the regime packages, which are generated from the workbook); the tests
/// check that every role has an entry for every regime and that each number is a regime account of that package.
/// </summary>
public sealed record PostingRoleMapFile
{
    public const int CurrentFormat = 1;

    public int Format { get; init; } = CurrentFormat;

    public required string Version { get; init; }

    public string? Source { get; init; }

    public required IReadOnlyList<PostingRoleEntry> Roles { get; init; }
}

/// <param name="Role">Name of a <see cref="PostingRole"/> member.</param>
/// <param name="Accounts">Regime code (TT133, TT200, TT99) to the default account number.</param>
public sealed record PostingRoleEntry(string Role, IReadOnlyDictionary<string, string> Accounts);

public sealed class PostingRoleMap
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    private readonly Dictionary<PostingRole, IReadOnlyDictionary<string, string>> _byRole;

    private PostingRoleMap(PostingRoleMapFile file, Dictionary<PostingRole, IReadOnlyDictionary<string, string>> byRole)
    {
        File = file;
        _byRole = byRole;
    }

    public PostingRoleMapFile File { get; }

    /// <summary>Default account number of <paramref name="role"/> in the regime, or null when the regime has none.</summary>
    public string? DefaultAccount(string regimeCode, PostingRole role) =>
        _byRole.TryGetValue(role, out var accounts) && accounts.TryGetValue(regimeCode.ToUpperInvariant(), out var number)
            ? number
            : null;

    public static PostingRoleMap Deserialize(string json)
    {
        var file = JsonSerializer.Deserialize<PostingRoleMapFile>(json, Options)
            ?? throw new InvalidDataException("Empty posting role map.");
        if (file.Format != PostingRoleMapFile.CurrentFormat)
        {
            throw new InvalidDataException($"Unsupported posting role map format {file.Format}.");
        }

        var byRole = new Dictionary<PostingRole, IReadOnlyDictionary<string, string>>();
        foreach (var entry in file.Roles)
        {
            if (!Enum.TryParse<PostingRole>(entry.Role, ignoreCase: false, out var role) || !Enum.IsDefined(role))
            {
                throw new InvalidDataException($"Unknown posting role '{entry.Role}'.");
            }

            if (!byRole.TryAdd(role, entry.Accounts))
            {
                throw new InvalidDataException($"Duplicate posting role '{entry.Role}'.");
            }
        }

        return new PostingRoleMap(file, byRole);
    }

    /// <summary>Loads the map embedded in this assembly (<c>PostingRoles/posting_roles.json</c>).</summary>
    public static PostingRoleMap LoadBuiltIn()
    {
        var assembly = typeof(PostingRoleMap).Assembly;
        var name = assembly.GetManifestResourceNames()
            .Single(n => n.EndsWith(".PostingRoles.posting_roles.json", StringComparison.Ordinal));
        return Deserialize(Read(assembly, name));
    }

    /// <summary>
    /// Problems of the map against the regime packages: a role without an entry, a regime without a number, and
    /// a number that is not a regime account (suggested TT99 detail rows do not count: they exist only on opt-in).
    /// </summary>
    public IReadOnlyList<string> Validate(IEnumerable<RegimePackage> packages)
    {
        var errors = new List<string>();
        foreach (var role in Enum.GetValues<PostingRole>())
        {
            if (!_byRole.ContainsKey(role))
            {
                errors.Add($"role {role}: no entry");
            }
        }

        foreach (var package in packages)
        {
            foreach (var role in Enum.GetValues<PostingRole>())
            {
                var number = DefaultAccount(package.Code, role);
                if (number is null)
                {
                    errors.Add($"role {role}: no account for {package.Code}");
                    continue;
                }

                var account = package.FindAccount(number);
                if (account is null)
                {
                    errors.Add($"role {role}: account {number} not in {package.Code}");
                }
                else if (account.Suggested)
                {
                    errors.Add($"role {role}: account {number} is only a suggested row in {package.Code}");
                }
            }
        }

        return errors;
    }

    private static string Read(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

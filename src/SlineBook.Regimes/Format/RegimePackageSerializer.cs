using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace SlineBook.Regimes.Format;

/// <summary>Reads, writes and validates regime package JSON.</summary>
public static class RegimePackageSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        // Keep Vietnamese readable in the files instead of \uXXXX escapes.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize(RegimePackage package) => JsonSerializer.Serialize(package, Options) + "\n";

    public static RegimePackage Deserialize(string json)
    {
        var package = JsonSerializer.Deserialize<RegimePackage>(json, Options)
            ?? throw new InvalidDataException("Empty regime package.");
        var errors = Validate(package);
        if (errors.Count > 0)
        {
            throw new InvalidDataException($"Invalid regime package {package.Code}: {string.Join("; ", errors)}");
        }

        return package;
    }

    /// <summary>Loads the packages embedded in this assembly (<c>Packages/*.json</c>).</summary>
    public static IReadOnlyList<RegimePackage> LoadBuiltIn()
    {
        var assembly = typeof(RegimePackageSerializer).Assembly;
        return assembly.GetManifestResourceNames()
            .Where(n => n.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && n.Contains(".Packages.", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(n => Deserialize(Read(assembly, n)))
            .ToList();
    }

    public static IReadOnlyList<string> Validate(RegimePackage package)
    {
        var errors = new List<string>();
        if (package.Format != RegimePackage.CurrentFormat)
        {
            errors.Add($"unsupported format {package.Format}");
        }

        var numbers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var account in package.Accounts)
        {
            if (!Domain.Accounts.Account.IsValidNumber(account.Number))
            {
                errors.Add($"invalid number '{account.Number}'");
            }

            if (!numbers.Add(account.Number))
            {
                errors.Add($"duplicate number {account.Number}");
            }

            if (string.IsNullOrWhiteSpace(account.Name))
            {
                errors.Add($"{account.Number}: empty name");
            }
        }

        foreach (var account in package.Accounts)
        {
            if (account.Parent is null)
            {
                if (account.Level != 1)
                {
                    errors.Add($"{account.Number}: level {account.Level} without parent");
                }

                continue;
            }

            var parent = package.FindAccount(account.Parent);
            if (parent is null)
            {
                errors.Add($"{account.Number}: parent {account.Parent} missing");
            }
            else if (parent.Level + 1 != account.Level || !account.Number.StartsWith(parent.Number, StringComparison.Ordinal))
            {
                errors.Add($"{account.Number}: inconsistent with parent {parent.Number}");
            }
            else if (parent.Suggested && !account.Suggested)
            {
                errors.Add($"{account.Number}: regime account under suggested parent {parent.Number}");
            }
        }

        foreach (var mapping in package.Mappings)
        {
            if (numbers.Contains(mapping.Number))
            {
                errors.Add($"mapping {mapping.Number}: account still exists in the package");
            }

            if (mapping.Kind == AccountMappingKind.Redirected && (mapping.Target is null || !numbers.Contains(mapping.Target)))
            {
                errors.Add($"mapping {mapping.Number}: target {mapping.Target} missing");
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

using System.Globalization;
using System.Text;
using SlineBook.Domain.Policies;

namespace SlineBook.UI.Shell;

public interface IModuleRegistry
{
    IReadOnlyList<ModuleDefinition> All { get; }

    ModuleDefinition? Find(string id);

    /// <summary>
    /// Modules visible to a user holding <paramref name="permissions"/> (null = system admin, sees everything) on a
    /// dataset with <paramref name="sectors"/> (<c>None</c> = do not filter by sector).
    /// </summary>
    IReadOnlyList<ModuleDefinition> Visible(IReadOnlySet<string>? permissions, BusinessSector sectors = BusinessSector.None);

    /// <summary>Ctrl+K search: matches title, group and keywords, ignoring case and Vietnamese diacritics.</summary>
    IReadOnlyList<ModuleDefinition> Search(string text, IReadOnlySet<string>? permissions, int max = 20, BusinessSector sectors = BusinessSector.None);
}

/// <summary>Holds module definitions registered by each feature area at start-up.</summary>
public sealed class ModuleRegistry : IModuleRegistry
{
    private readonly List<ModuleDefinition> _modules = [];

    public ModuleRegistry(IEnumerable<ModuleDefinition> modules)
    {
        foreach (var module in modules)
        {
            if (_modules.Any(m => m.Id == module.Id))
            {
                throw new InvalidOperationException($"Duplicate module id '{module.Id}'.");
            }

            _modules.Add(module);
        }

        _modules.Sort((a, b) => a.Order.CompareTo(b.Order));
    }

    public IReadOnlyList<ModuleDefinition> All => _modules;

    public ModuleDefinition? Find(string id) => _modules.FirstOrDefault(m => m.Id == id);

    public IReadOnlyList<ModuleDefinition> Visible(IReadOnlySet<string>? permissions, BusinessSector sectors = BusinessSector.None) =>
        _modules
            .Where(m => permissions is null || m.Permission is null || permissions.Contains(m.Permission))
            .Where(m => sectors == BusinessSector.None || m.AppliesTo(sectors))
            .ToList();

    public IReadOnlyList<ModuleDefinition> Search(string text, IReadOnlySet<string>? permissions, int max = 20, BusinessSector sectors = BusinessSector.None)
    {
        var visible = Visible(permissions, sectors);
        var terms = Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (terms.Length == 0)
        {
            return visible.Take(max).ToList();
        }

        return visible
            .Select(m => (Module: m, Haystack: Normalize(string.Join(' ', [m.Title, m.Group, m.MenuGroup, .. m.Keywords ?? []]))))
            .Where(x => terms.All(t => x.Haystack.Contains(t, StringComparison.Ordinal)))
            .OrderBy(x => Normalize(x.Module.Title).StartsWith(terms[0], StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(x => x.Module.Order)
            .Take(max)
            .Select(x => x.Module)
            .ToList();
    }

    /// <summary>Lower-case, without diacritics ("Tiền mặt" → "tien mat", "Đ" → "d").</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var decomposed = value.Trim().ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}

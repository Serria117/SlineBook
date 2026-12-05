using SlineBook.Regimes.Format;

namespace SlineBook.Regimes.Catalog;

/// <summary>
/// Regimes from the packages embedded in this assembly (generated from the owner's v2 workbook).
/// Listed in the order TT99, TT200, TT133 (newest first).
/// </summary>
public sealed class BuiltInRegimeCatalog : IRegimeCatalog
{
    private static readonly string[] DisplayOrder = ["TT99", "TT200", "TT133"];

    private readonly IReadOnlyList<RegimePackage> _packages;
    private readonly IReadOnlyList<RegimeDescriptor> _descriptors;

    public BuiltInRegimeCatalog()
        : this(RegimePackageSerializer.LoadBuiltIn())
    {
    }

    public BuiltInRegimeCatalog(IEnumerable<RegimePackage> packages)
    {
        _packages = packages
            .OrderBy(p => Array.IndexOf(DisplayOrder, p.Code) is var i && i < 0 ? int.MaxValue : i)
            .ThenBy(p => p.Code, StringComparer.Ordinal)
            .ToList();
        _descriptors = _packages.Select(p => new RegimeDescriptor(p.Code, p.Version, p.Name, p.ShortName)).ToList();
    }

    public IReadOnlyList<RegimeDescriptor> GetAvailable() => _descriptors;

    public RegimeDescriptor? Find(string code) =>
        _descriptors.FirstOrDefault(r => string.Equals(r.Code, code, StringComparison.OrdinalIgnoreCase));

    public RegimePackage? GetPackage(string code) =>
        _packages.FirstOrDefault(p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<RegimePackage> Packages => _packages;
}

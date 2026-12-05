namespace SlineBook.Regimes.Catalog;

/// <summary>
/// Built-in regimes. In P1 this only carries identification metadata; P3 replaces it with a catalogue
/// read from the embedded package JSON files (chart of accounts from the owner's v2 workbook).
/// </summary>
public sealed class BuiltInRegimeCatalog : IRegimeCatalog
{
    public const string PackageVersion = "2026.1";

    private static readonly RegimeDescriptor[] Regimes =
    [
        new("TT99", PackageVersion, "Thông tư 99/2025/TT-BTC", "TT99"),
        new("TT200", PackageVersion, "Thông tư 200/2014/TT-BTC", "TT200"),
        new("TT133", PackageVersion, "Thông tư 133/2016/TT-BTC", "TT133"),
    ];

    public IReadOnlyList<RegimeDescriptor> GetAvailable() => Regimes;

    public RegimeDescriptor? Find(string code) =>
        Regimes.FirstOrDefault(r => string.Equals(r.Code, code, StringComparison.OrdinalIgnoreCase));
}

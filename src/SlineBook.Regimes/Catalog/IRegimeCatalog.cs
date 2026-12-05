using SlineBook.Regimes.Format;

namespace SlineBook.Regimes.Catalog;

/// <summary>Lists the regime packages the user can choose when creating a dataset.</summary>
public interface IRegimeCatalog
{
    IReadOnlyList<RegimeDescriptor> GetAvailable();

    RegimeDescriptor? Find(string code);

    /// <summary>The latest package of a regime, or null when unknown.</summary>
    RegimePackage? GetPackage(string code);
}
